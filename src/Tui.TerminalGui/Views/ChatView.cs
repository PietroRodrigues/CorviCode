// Área rolável do chat: linhas com quebra, barra lateral e cor por papel.
// Origem: ChatView.tsx + chatIndicators.ts + responseMetrics.ts da TUI OpenTUI.
// Finalidade: exibir SessionState.Messages com diferenciação visual entre
// usuário, assistente, sistema/erro, pensamento e ferramentas; somente leitura.
using CorviCode.Tui.App;
using CorviCode.Tui.State;
using Terminal.Gui.App;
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
    public Terminal.Gui.Drawing.Attribute BarAttribute => new(BarColor, Theme.Background);

    public Terminal.Gui.Drawing.Attribute TextAttribute => new(TextColor, Theme.Background);

    public Color BarColor => Kind switch
    {
        ChatLineKind.User or ChatLineKind.Assistant or ChatLineKind.Info or
            ChatLineKind.Thought or ChatLineKind.Tool or ChatLineKind.ToolOk => Theme.Accent,
        ChatLineKind.System or ChatLineKind.ToolError or ChatLineKind.Error or
            ChatLineKind.Cancelled => Theme.Error,
        _ => Theme.Muted
    };

    public Color TextColor => Kind switch
    {
        ChatLineKind.System or ChatLineKind.ToolError or ChatLineKind.Error or
            ChatLineKind.Cancelled => Theme.Error,
        ChatLineKind.ToolOk => Theme.Success,
        ChatLineKind.Thought or ChatLineKind.Info => Theme.Muted,
        _ => Theme.Text
    };
}

/// <summary>Formatação pura do transcript: testável sem driver de terminal.</summary>
public static class ChatFormatter
{
    public static IReadOnlyList<ChatLine> Format(
        IReadOnlyList<ChatMessage> messages,
        int width,
        string thinking = "")
    {
        var contentWidth = Math.Max(8, width - 2);
        if (messages.Count == 0)
        {
            return
            [
                new ChatLine(Cst.TuiText.ChatEmptyTitle, ChatLineKind.User, string.Empty),
                new ChatLine(Cst.TuiText.ChatEmptySubtitle, ChatLineKind.Info, string.Empty)
            ];
        }

        var lines = new List<ChatLine>();
        foreach (var message in messages)
        {
            var (prefix, kind, bar) = Describe(message);
            var text = prefix + message.Text +
                       (message.Streaming ? Cst.TuiText.StreamingSuffix : string.Empty);
            AppendWrapped(lines, text, kind, bar, contentWidth);

            if (message.Metrics is { Length: > 0 } metrics)
            {
                AppendWrapped(
                    lines,
                    metrics,
                    ChatLineKind.Info,
                    Cst.TuiText.ThinBar,
                    contentWidth);
            }
        }

        if (!string.IsNullOrEmpty(thinking) &&
            messages[^1] is { Role: ChatRole.Assistant, Streaming: true, Text.Length: 0 })
        {
            AppendWrapped(
                lines,
                $"{Cst.TuiText.ThinkingPrefix}{thinking}",
                ChatLineKind.Thought,
                Cst.TuiText.ThinBar,
                contentWidth);
        }

        for (var index = 0; index < lines.Count; index++)
        {
            if (lines[index].Text.Contains(Cst.TuiStatus.CancelledMarker, StringComparison.Ordinal))
            {
                lines[index] = lines[index] with
                {
                    Kind = ChatLineKind.Cancelled,
                    Bar = Cst.TuiText.ThinBar
                };
            }
        }

        return lines;
    }

    private static (string Prefix, ChatLineKind Kind, string Bar) Describe(ChatMessage message)
    {
        switch (message.Role)
        {
            case ChatRole.User:
                return ($"{Cst.TuiRoles.User}: ", ChatLineKind.User, Cst.TuiText.UserBar);
            case ChatRole.Assistant:
                return ($"{Cst.TuiRoles.Assistant}: ", ChatLineKind.Assistant, Cst.TuiText.ThinBar);
            case ChatRole.Thought:
                return ($"{Cst.TuiRoles.Thought} · ", ChatLineKind.Thought, Cst.TuiText.ThinBar);
            case ChatRole.Tool:
            {
                var marker = message.Ok switch
                {
                    true => Cst.TuiText.ToolMarkerOk,
                    false => Cst.TuiText.ToolMarkerError,
                    null => Cst.TuiText.ToolMarkerNeutral
                };
                var kind = message.Ok switch
                {
                    true => ChatLineKind.ToolOk,
                    false => ChatLineKind.ToolError,
                    null => ChatLineKind.Tool
                };
                var name = message.Name ?? Cst.TuiRoles.ToolFallback;
                return ($"{marker} {name} · ", kind, Cst.TuiText.ThinBar);
            }
            default:
            {
                var isError = message.Text.StartsWith("erro:", StringComparison.OrdinalIgnoreCase);
                return ($"{Cst.TuiRoles.System}: ",
                    isError ? ChatLineKind.Error : ChatLineKind.System,
                    Cst.TuiText.ThinBar);
            }
        }
    }

    private static void AppendWrapped(
        List<ChatLine> lines,
        string text,
        ChatLineKind kind,
        string bar,
        int width)
    {
        foreach (var paragraph in text.Split('\n'))
        {
            if (paragraph.Length == 0)
            {
                lines.Add(new ChatLine(string.Empty, kind, bar));
                continue;
            }

            var remaining = paragraph;
            while (remaining.Length > 0)
            {
                if (remaining.Length <= width)
                {
                    lines.Add(new ChatLine(remaining, kind, bar));
                    break;
                }

                var cut = remaining.LastIndexOf(' ', width);
                if (cut < Math.Max(1, width / 2))
                {
                    cut = width;
                }

                lines.Add(new ChatLine(remaining[..cut].TrimEnd(), kind, bar));
                remaining = remaining[cut..].TrimStart();
            }
        }
    }
}

public sealed class ChatView : View
{
    private IReadOnlyList<ChatMessage> _messages = [];
    private IReadOnlyList<ChatLine> _lines = [];
    private string _thinking = string.Empty;
    private int _width;
    private int _top;
    private bool _scrolledUp;

    public ChatView()
    {
        // O chat é somente leitura: não disputa o foco com o prompt.
        CanFocus = false;
        Theme.Apply(this);
        Rebuild();
    }

    public IReadOnlyList<ChatLine> Lines => _lines;

    public void SetMessages(IReadOnlyList<ChatMessage> messages, string thinking = "")
    {
        _messages = messages;
        _thinking = thinking;
        Rebuild();
        if (!_scrolledUp)
        {
            _top = MaxTop;
        }

        SetNeedsDraw();
    }

    protected override bool OnDrawingContent(DrawContext? context)
    {
        if (Viewport.Width != _width)
        {
            Rebuild();
            _top = _scrolledUp ? Math.Clamp(_top, 0, MaxTop) : MaxTop;
        }

        var driver = App?.Driver;
        if (driver is null || Viewport.Width <= 0 || Viewport.Height <= 0)
        {
            return base.OnDrawingContent(context);
        }

        var width = Viewport.Width;
        var height = Viewport.Height;
        var blank = new string(' ', width);
        driver.SetAttribute(new Terminal.Gui.Drawing.Attribute(Theme.Text, Theme.Background));
        for (var row = 0; row < height; row++)
        {
            driver.Move(Frame.X, Frame.Y + row);
            driver.AddStr(blank);
        }

        var chatRow = 0;
        if (_scrolledUp && _top > 0)
        {
            driver.SetAttribute(new Terminal.Gui.Drawing.Attribute(Theme.Accent, Theme.PanelAlt));
            driver.Move(Frame.X, Frame.Y);
            driver.AddStr($" {Cst.TuiText.JumpLatest}".PadRight(width)[..width]);
            chatRow = 1;
        }

        for (var visible = 0; visible < height - chatRow; visible++)
        {
            var index = _top + visible;
            if (index >= _lines.Count)
            {
                break;
            }

            var line = _lines[index];
            var screenY = Frame.Y + chatRow + visible;
            driver.SetAttribute(line.BarAttribute);
            driver.Move(Frame.X, screenY);
            driver.AddStr(line.Bar.Length > 0 ? line.Bar[..1] : " ");

            driver.SetAttribute(line.TextAttribute);
            driver.Move(Frame.X + 1, screenY);
            var text = line.Text.Length > width - 1
                ? line.Text[..(width - 1)]
                : line.Text.PadRight(width - 1);
            driver.AddStr(text);
        }

        context?.AddDrawnRectangle(Viewport);
        return true;
    }

    protected override bool OnMouseEvent(Mouse mouse)
    {
        if (mouse.Flags == MouseFlags.WheeledUp)
        {
            _scrolledUp = true;
            _top = Math.Max(0, _top - 1);
            SetNeedsDraw();
            mouse.Handled = true;
            return true;
        }

        if (mouse.Flags == MouseFlags.WheeledDown)
        {
            _top = Math.Min(MaxTop, _top + 1);
            _scrolledUp = _top < MaxTop;
            SetNeedsDraw();
            mouse.Handled = true;
            return true;
        }

        if (mouse.Flags == MouseFlags.LeftButtonClicked &&
            _scrolledUp && _top > 0 &&
            mouse.Position is { Y: 0 })
        {
            _scrolledUp = false;
            _top = MaxTop;
            SetNeedsDraw();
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
