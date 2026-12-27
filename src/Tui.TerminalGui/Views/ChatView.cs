using System.Text;
using CorviCode.Tui.App;
using CorviCode.Tui.State;
using Terminal.Gui.Drivers;
using Terminal.Gui.Drawing;
using Terminal.Gui.Input;
using Terminal.Gui.ViewBase;
using Cst = Contracts.Constants.Constants;

namespace CorviCode.Tui.Views;

public enum ChatLineKind
{
    Empty,
    User,
    Assistant,
    System,
    Info,
    Thought,
    Tool,
    ToolOk,
    ToolError,
    Error,
    Cancelled
}

public sealed record ChatLine(string Text, ChatLineKind Kind, string Bar)
{
    public Terminal.Gui.Drawing.Attribute BarAttribute => new(BarColor, BackgroundColor);

    public Terminal.Gui.Drawing.Attribute TextAttribute => new(TextColor, BackgroundColor);

    public Color BackgroundColor => Kind == ChatLineKind.User ? Theme.PanelAlt : Theme.Background;

    public Color BarColor => Kind switch
    {
        ChatLineKind.User or ChatLineKind.Assistant or ChatLineKind.Info => Theme.Accent,
        ChatLineKind.Thought => Theme.Muted,
        ChatLineKind.Tool => Theme.Accent,
        ChatLineKind.ToolOk => Theme.Success,
        ChatLineKind.ToolError or ChatLineKind.Error => Theme.Error,
        ChatLineKind.Cancelled => Theme.Accent,
        _ => Theme.Muted
    };

    public Color TextColor => Kind switch
    {
        ChatLineKind.Error or ChatLineKind.ToolError => Theme.Error,
        ChatLineKind.Cancelled or ChatLineKind.Tool => Theme.Accent,
        ChatLineKind.ToolOk => Theme.Success,
        ChatLineKind.System or ChatLineKind.Thought or ChatLineKind.Info => Theme.Muted,
        _ => Theme.Text
    };
}

public sealed class ChatView : View
{
    private IReadOnlyList<ChatMessage> _messages = [];
    private IReadOnlyList<ChatLine> _lines = [];
    private int _top;
    private int _width;
    private bool _scrolledUp;
    private string _thinking = string.Empty;

    // Seleção de texto por clique + arrasto do mouse no histórico (paridade
    // com a seleção de tela do OpenTUI no legado da branch main): mouse grab
    // no press (padrão IMouseGrabHandler da Terminal.Gui v2), extensão no
    // movimento e seleção persistente após o release até ser copiada ou
    // substituída por um novo clique.
    private int _anchorRow = -1;
    private int _endRow = -1;
    private bool _hasSelection;
    private bool _dragging;

    public event EventHandler? JumpToLatestClicked;

    public ChatView()
    {
        CanFocus = false;
        Theme.Apply(this);
        MouseBindings.ReplaceCommands(MouseFlags.LeftButtonClicked);
        MouseBindings.ReplaceCommands(MouseFlags.WheeledUp);
        MouseBindings.ReplaceCommands(MouseFlags.WheeledDown);
    }

    /// <summary>
    /// Texto puro das linhas selecionadas (sem barras/cores). Persiste após
    /// soltar o botão do mouse — é o que o Ctrl+C copia (paridade com
    /// <c>renderer.getSelection().getSelectedText()</c> do legado).
    /// </summary>
    public string SelectedText
    {
        get
        {
            if (!_hasSelection || _anchorRow < 0 || _endRow < 0)
            {
                return string.Empty;
            }

            var start = Math.Min(_anchorRow, _endRow);
            var end = Math.Max(_anchorRow, _endRow);
            if (start >= _lines.Count)
            {
                return string.Empty;
            }

            end = Math.Min(end, _lines.Count - 1);

            var sb = new StringBuilder();
            for (var i = start; i <= end; i++)
            {
                if (i > start)
                {
                    sb.AppendLine();
                }
                sb.Append(_lines[i].Text);
            }
            return sb.ToString();
        }
    }

    /// <summary>Indica se há seleção ativa (persiste após o release do mouse).</summary>
    public bool HasSelection => _hasSelection;

    /// <summary>Índice da primeira linha selecionada; -1 sem seleção.</summary>
    public int SelectionStart => _hasSelection ? Math.Min(_anchorRow, _endRow) : -1;

    /// <summary>Índice da última linha selecionada; -1 sem seleção.</summary>
    public int SelectionEnd => _hasSelection ? Math.Max(_anchorRow, _endRow) : -1;

    /// <summary>Quantidade de linhas selecionadas.</summary>
    public int SelectionLength => _hasSelection && _anchorRow >= 0 && _endRow >= 0
        ? Math.Abs(_endRow - _anchorRow) + 1
        : 0;

    /// <summary>Topo visível do histórico (índice da linha na linha 0 do viewport).</summary>
    internal int VisibleTop => _top;

    /// <summary>Limpa a seleção sem apagar o texto do histórico.</summary>
    public void ClearSelection()
    {
        if (!_hasSelection && _anchorRow < 0 && _endRow < 0)
        {
            return;
        }

        _hasSelection = false;
        _anchorRow = -1;
        _endRow = -1;
        SetNeedsDraw();
    }

    /// <summary>Seleciona todo o histórico de linhas.</summary>
    public bool SelectAll()
    {
        if (_lines.Count == 0)
        {
            return false;
        }

        _anchorRow = 0;
        _endRow = _lines.Count - 1;
        _hasSelection = true;
        SetNeedsDraw();
        return true;
    }

    public void SetMessages(IReadOnlyList<ChatMessage> messages, bool forceScroll = false)
    {
        _messages = messages;
        Rebuild();
        var wasAtBottom = !_scrolledUp;
        if (forceScroll || wasAtBottom)
        {
            _top = MaxTop;
            _scrolledUp = false;
        }
        else
        {
            _top = Math.Clamp(_top, 0, MaxTop);
            _scrolledUp = _top < MaxTop;
        }

        SetNeedsDraw();
    }

    /// <summary>Pontos de "pensando" exibidos antes do primeiro token do turno.</summary>
    public void SetThinking(string thinkingDots = "")
    {
        if (_thinking == thinkingDots)
        {
            return;
        }

        _thinking = thinkingDots;
        SetMessages(_messages);
    }

    public void ScrollUp(int lines = 1)
    {
        _top = Math.Max(0, _top - Math.Max(1, lines));
        _scrolledUp = _top < MaxTop;
        SetNeedsDraw();
    }

    public void ScrollDown(int lines = 1)
    {
        _top = Math.Min(MaxTop, _top + Math.Max(1, lines));
        _scrolledUp = _top < MaxTop;
        SetNeedsDraw();
    }

    public void ScrollToBottom()
    {
        _top = MaxTop;
        _scrolledUp = false;
        SetNeedsDraw();
    }

    /// <summary>
    /// Texto puro do histórico (sem barras/cores), para cópia programática
    /// integral. A seleção visual por clique + arrasto do mouse está
    /// disponível via <see cref="SelectedText"/>, <see cref="SelectionStart"/>,
    /// <see cref="SelectionEnd"/>, <see cref="SelectionLength"/> e
    /// <see cref="HasSelection"/>; este método retorna a transcrição completa
    /// para levar ao clipboard do sistema operacional.
    /// </summary>
    public string CopyableText()
    {
        if (_messages.Count == 0)
        {
            return string.Empty;
        }

        return string.Join(
            Environment.NewLine,
            ChatFormatter.Format(_messages, Math.Max(40, _width), _thinking)
                .Select(line => line.Text));
    }

    protected override bool OnDrawingContent(DrawContext? context)
    {
        var driver = GetDriver();
        if (driver is null)
        {
            return true;
        }

        if (Viewport.Width != _width)
        {
            Rebuild();
        }

        _top = Math.Clamp(_top, 0, MaxTop);
        _scrolledUp = _top < MaxTop;

        var width = Viewport.Width;
        var height = Viewport.Height;
        var padding = new string(' ', Cst.TuiLimits.ChatHorizontalPadding);
        var paddingWidth = padding.Length;
        var selectionStart = Math.Min(_anchorRow, _endRow);
        var selectionEnd = Math.Max(_anchorRow, _endRow);
        var showSelection = _hasSelection || _dragging;
        for (var row = 0; row < height; row++)
        {
            var index = _top + row;
            var screenY = Frame.Y + row;
            var line = index < _lines.Count
                ? _lines[index]
                : new ChatLine(string.Empty, ChatLineKind.Empty, " ");

            var isSelected = showSelection && index >= selectionStart && index <= selectionEnd;

            var barAttr = isSelected
                ? new Terminal.Gui.Drawing.Attribute(line.TextAttribute.Foreground, line.BarAttribute.Background)
                : line.BarAttribute;

            var textAttr = isSelected
                ? new Terminal.Gui.Drawing.Attribute(line.BarAttribute.Background, line.TextAttribute.Foreground)
                : line.TextAttribute;

            driver.SetAttribute(barAttr);
            driver.Move(Frame.X, screenY);
            driver.AddStr(line.Bar);

            driver.SetAttribute(textAttr);
            driver.Move(Frame.X + 1, screenY);
            var textWidth = Math.Max(0, width - 1 - paddingWidth);
            var content = padding + line.Text;
            var fitted = content.Length > textWidth
                ? content[..textWidth]
                : content.PadRight(textWidth);
            driver.AddStr(fitted);
        }

        // Indicador discreto quando o usuário subiu durante streaming.
        if (_scrolledUp && _top > 0)
        {
            var hint = Cst.TuiText.JumpLatest;
            var x = Frame.X + Math.Max(1, width - hint.Length - 2);
            driver.SetAttribute(new Terminal.Gui.Drawing.Attribute(Theme.Accent, Theme.Background));
            driver.Move(x, Frame.Y);
            driver.AddStr(hint);
        }

        context?.AddDrawnRectangle(Viewport);
        return true;
    }

    /// <summary>
    /// Clique no indicador "ir para o fim" (linha 0, somente com a view
    /// rolada para cima): volta ao fim e notifica o dono da view.
    /// </summary>
    public bool TryHandleJumpLatestClick(int y, MouseFlags flags)
    {
        if (flags != MouseFlags.LeftButtonClicked)
        {
            return false;
        }

        if (!_scrolledUp || _top <= 0 || y != 0)
        {
            return false;
        }

        ScrollToBottom();
        JumpToLatestClicked?.Invoke(this, EventArgs.Empty);
        return true;
    }

    /// <summary>
    /// Lógica pura da seleção por mouse (testável sem driver — <c>ChatView</c>
    /// é sealed). <paramref name="viewY"/> é relativo à view (<c>mouse.Position.Y</c>
    /// na v2; NÃO subtrair <c>Frame.Y</c>). Pressed inicia um novo arrasto;
    /// eventos intermediários estendem a seleção; Released finaliza
    /// mantendo-a. Na linha 0 com scroll ativo, cede ao clique do indicador
    /// "jump to latest".
    /// </summary>
    internal bool TryHandleSelectionMouse(int viewY, MouseFlags flags)
    {
        if (flags.HasFlag(MouseFlags.LeftButtonPressed))
        {
            // O indicador "jump to latest" é clicado via LeftButtonClicked;
            // na linha 0 rolada para cima, o press não vira seleção.
            if (_scrolledUp && _top > 0 && viewY == 0)
            {
                return false;
            }

            if (_lines.Count == 0)
            {
                return false;
            }

            _anchorRow = _endRow = Math.Clamp(_top + viewY, 0, _lines.Count - 1);
            _hasSelection = false;
            _dragging = true;
            SetNeedsDraw();
            return true;
        }

        if (_dragging && !flags.HasFlag(MouseFlags.LeftButtonReleased))
        {
            // Durante o grab, movimento chega como qualquer evento (ex.:
            // PositionReport); coordenadas podem sair do viewport -> clamp.
            _endRow = Math.Clamp(_top + viewY, 0, Math.Max(0, _lines.Count - 1));
            _hasSelection = true;
            SetNeedsDraw();
            return true;
        }

        if (flags.HasFlag(MouseFlags.LeftButtonReleased))
        {
            if (!_dragging)
            {
                return false;
            }

            // A seleção PERMANECE visível/copiável após soltar o botão
            // (regressão: a implementação antiga zerava aqui e o Ctrl+C
            // nunca copiava o chat).
            _dragging = false;
            SetNeedsDraw();
            return true;
        }

        return false;
    }

    protected override bool OnMouseEvent(Mouse mouse)
    {
        if (mouse.Flags == MouseFlags.WheeledUp)
        {
            ScrollUp();
            mouse.Handled = true;
            return true;
        }

        if (mouse.Flags == MouseFlags.WheeledDown)
        {
            ScrollDown();
            mouse.Handled = true;
            return true;
        }

        // mouse.Position na v2 é relativo à view (ScreenPosition é que é
        // relativo à tela); viewY alimenta a lógica pura acima.
        var viewY = mouse.Position?.Y ?? -1;

        // Seleção por arrasto — ciclo de grab documentado em
        // IMouseGrabHandler: no press a view passa a receber todos os
        // eventos de mouse (incluindo movimento) até o release.
        if (mouse.Flags.HasFlag(MouseFlags.LeftButtonPressed) &&
            TryHandleSelectionMouse(viewY, mouse.Flags))
        {
            App?.Mouse.GrabMouse(this);
            mouse.Handled = true;
            return true;
        }

        if ((_dragging || mouse.Flags.HasFlag(MouseFlags.LeftButtonReleased)) &&
            TryHandleSelectionMouse(viewY, mouse.Flags))
        {
            if (mouse.Flags.HasFlag(MouseFlags.LeftButtonReleased))
            {
                App?.Mouse.UngrabMouse();
            }

            mouse.Handled = true;
            return true;
        }

        if (TryHandleJumpLatestClick(mouse.Position?.Y ?? -1, mouse.Flags))
        {
            mouse.Handled = true;
            return true;
        }

        return base.OnMouseEvent(mouse);
    }

    private int MaxTop => Math.Max(0, _lines.Count - Math.Max(1, Viewport.Height - 1));

    private void Rebuild()
    {
        _width = Viewport.Width;
        _lines = ChatFormatter.Format(
            _messages,
            Math.Max(8, _width),
            _thinking);
    }
}
