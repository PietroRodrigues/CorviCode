// Campo de prompt: painel dedicado acima do rodapé com margem interna,
// placeholder, área multi-linha, barra lateral de foco e linha auxiliar de estado.
// Origem: InputBar.tsx da TUI OpenTUI.
// Finalidade: capturar o texto do usuário, expor Submitted/ValueChanged e
// permitir que o App intercepte teclas antes do tratamento padrão da v2.
using Terminal.Gui.Drawing;
using Terminal.Gui.Input;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;
using Cst = Contracts.Constants.Constants;

namespace CorviCode.Tui.Views;

public sealed class InputView : View
{
    // TextView é marcado obsoleto na v2 (sucedâneo: EditorView de tui-cs/Editor,
    // uma dependência externa nova). Mantido por ora: o prompt usa a API estável
    // do TextView da série 2.x, coberta por testes verdes; a migração é decisão
    // adiada — BT-19 em docs/BacklogTUI.md.
#pragma warning disable CS0618
    /// <summary>TextView com interceptação: o App consome teclas globais/menu.</summary>
    private sealed class PromptField : TextView
#pragma warning restore CS0618
    {
        public event Func<Key, bool>? Intercept;

        protected override bool OnKeyDown(Key key) =>
            Intercept?.Invoke(key) == true || base.OnKeyDown(key);

        /// <summary>
        /// Consome todo o botão direito antes do base: o TextView da v2 abre
        /// um PopoverMenu ("Select All"/"Copy" — a janelinha azul) no
        /// RightButtonClicked. Nesta TUI o menu não deve existir; o clique
        /// esquerdo segue para o base (seleção por mouse é nativa).
        /// </summary>
        protected override bool OnMouseEvent(Mouse mouse)
        {
            if (mouse.Flags.HasFlag(MouseFlags.RightButtonPressed) ||
                mouse.Flags.HasFlag(MouseFlags.RightButtonReleased) ||
                mouse.Flags.HasFlag(MouseFlags.RightButtonClicked))
            {
                mouse.Handled = true;
                return true;
            }

            return base.OnMouseEvent(mouse);
        }

        public void EnsureCursorVisible()
        {
            PositionCursor();
        }

        /// <summary>
        /// Cola seguindo o fluxo nativo da v2: sanitiza (OnSanitizingPaste) e
        /// insere no cursor substituindo a seleção (OnPaste), sem depender de
        /// busca por índice do texto selecionado.
        /// </summary>
        public void PasteText(string text) => OnPaste(OnSanitizingPaste(text));
    }

    private readonly Label _prompt = new()
    {
        Text = Cst.TuiText.InputPrompt,
        X = Pos.Absolute(0),
        Y = Pos.Absolute(0),
        Width = Dim.Absolute(1),
        Height = Dim.Fill()
    };

    private readonly PromptField _field = new()
    {
        X = Pos.Absolute(1),
        Y = Pos.Absolute(0),
        Width = Dim.Fill() - 1,
        Height = Dim.Fill(),
        CanFocus = true,
        WordWrap = true,
        Multiline = true
    };

    private readonly Label _hint = new()
    {
        X = Pos.Absolute(1),
        Y = Pos.AnchorEnd(1),
        Width = Dim.Fill() - 1,
        Height = Dim.Absolute(1)
    };

    public event EventHandler<string>? Submitted;

    public event EventHandler<string>? ValueChanged;

    public event EventHandler<int>? DesiredHeightChanged;

    /// <summary>Teclas globais do App; true consome a tecla (não chega ao campo).</summary>
    public event Func<Key, bool>? KeyIntercept
    {
        add => _field.Intercept += value;
        remove => _field.Intercept -= value;
    }

    public InputView()
    {
        // Na v2, SetFocus() num subview só funciona se TODA a cadeia de
        // SuperViews tiver CanFocus = true; sem isto o PromptField nunca
        // recebe foco.
        CanFocus = true;
        TabStop = Terminal.Gui.ViewBase.TabBehavior.TabStop;
        BorderStyle = LineStyle.Single;
        Theme.Apply(this);
        Theme.ApplyAccent(_prompt);
        Theme.Apply(_field);
        _hint.SetScheme(new Scheme
        {
            Normal = new Terminal.Gui.Drawing.Attribute(Theme.Muted, Theme.Background),
            Focus = new Terminal.Gui.Drawing.Attribute(Theme.Muted, Theme.Background)
        });

        _field.DrawingContent += OnFieldDrawingContent;
        _field.ContentsChanged += (_, _) =>
        {
            ValueChanged?.Invoke(this, Value);
            DesiredHeightChanged?.Invoke(this, DesiredHeight);
        };
        _field.FocusedChanged += (_, _) => RefreshFocusBar();
        Add(_prompt, _field, _hint);
        RefreshFocusBar();

        // Rede de segurança contra a "janelinha azul" (PopoverMenu nativo do
        // TextView no botão direito): além do consumo das flags no
        // PromptField.OnMouseEvent, neutraliza os gatilhos do menu.
        if (_field.ContextMenu is { } contextMenu)
        {
            contextMenu.MouseFlags = MouseFlags.None;
        }
    }

    public string Value => _field.Text?.ToString() ?? string.Empty;

    public string SelectedText => _field.SelectedText?.ToString() ?? string.Empty;

    public int DesiredHeight
    {
        get
        {
            var width = Math.Max(8, Viewport.Width - 3); // borda + barra + margem interna
            var text = Value;
            var lines = CountDisplayLines(text, width);
            var min = Cst.TuiLimits.InputPanelMinHeight;
            var max = Cst.TuiLimits.InputPanelMaxHeight;
            return Math.Clamp(lines + 2, min, max); // +2 = bordas superior/inferior
        }
    }

    public void Clear() => _field.Text = string.Empty;

    public void ClearSelection()
    {
        // Deseleção sem deletar: IsSelecting = false zera a seleção
        // (SelectedLength -> 0) preservando o texto digitado. Cut()
        // reescreveria o clipboard e apagaria o conteúdo selecionado.
        if (_field.SelectedLength > 0)
        {
            _field.IsSelecting = false;
        }
    }

    /// <summary>Seleciona todo o texto do prompt (atalho nativo: Ctrl+A).</summary>
    public bool SelectAll() => _field.SelectAll();

    public void SetText(string text)
    {
        _field.Text = text;
        _field.MoveEnd();
        DesiredHeightChanged?.Invoke(this, DesiredHeight);
        _field.EnsureCursorVisible();
    }

    public void InsertNewLine()
    {
        _field.InsertText(Cst.TuiText.NewLine);
        DesiredHeightChanged?.Invoke(this, DesiredHeight);
        _field.EnsureCursorVisible();
    }

    /// <summary>
    /// Cola texto no cursor, substituindo a seleção atual (se houver).
    /// A substituição é feita pelo fluxo nativo da v2 (OnPaste), então
    /// funciona mesmo quando o trecho selecionado se repete no texto.
    /// </summary>
    public void Paste(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        var normalized = text
            .Replace("\r\n", Cst.TuiText.NewLine)
            .Replace('\r', '\n');

        _field.PasteText(normalized);
        DesiredHeightChanged?.Invoke(this, DesiredHeight);
        _field.EnsureCursorVisible();
    }

    /// <summary>Coloca o foco no campo de prompt; false se a view ainda não estiver no app.</summary>
    public bool FocusField() => _field.SetFocus();

    public void UpdateHint(string agent, string model, string status)
    {
        _hint.Text = string.Format(Cst.TuiText.InputHintTemplate, agent, model, status);
    }

    private void RefreshFocusBar()
    {
        if (_field.HasFocus)
        {
            Theme.ApplyAccent(_prompt);
        }
        else
        {
            Theme.Apply(_prompt);
            _prompt.SetScheme(new Scheme(_prompt.GetScheme())
            {
                Normal = new Terminal.Gui.Drawing.Attribute(Theme.Muted, Theme.Background)
            });
        }

        _prompt.SetNeedsDraw();
    }

    private void OnFieldDrawingContent(object? sender, DrawEventArgs e)
    {
        if (!string.IsNullOrEmpty(Value))
        {
            return;
        }

        var viewport = _field.Viewport;
        if (viewport.Width <= 0 || viewport.Height <= 0)
        {
            return;
        }

        _field.SetAttribute(new Terminal.Gui.Drawing.Attribute(Theme.Muted, Theme.Background));
        _field.Move(0, 0);
        var placeholder = Cst.TuiText.InputPlaceholder;
        var text = placeholder.Length > viewport.Width
            ? placeholder[..viewport.Width]
            : placeholder.PadRight(viewport.Width);
        _field.AddStr(text);
    }

    /// <summary>Submete o texto atual (Enter tratado pelo App).</summary>
    public void SubmitCurrent()
    {
        var text = Value.Trim();
        if (text.Length == 0)
        {
            return;
        }

        Submitted?.Invoke(this, text);
    }

    private static int CountDisplayLines(string text, int width)
    {
        if (string.IsNullOrEmpty(text))
        {
            return 1;
        }

        var normalized = text.Replace("\r\n", "\n").Replace('\r', '\n');
        var total = 0;
        foreach (var paragraph in normalized.Split('\n'))
        {
            var len = paragraph.Length;
            total += Math.Max(1, (len + width - 1) / width);
        }

        return Math.Max(1, total);
    }
}
