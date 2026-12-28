// Formatação pura do transcript: testável sem driver de terminal.
// Origem: ChatView.tsx + chatIndicators.ts + responseMetrics.ts da TUI OpenTUI.
// Finalidade: converter SessionState.Messages em linhas com quebra, barra
// lateral, cor por papel e espaçamento vertical entre turnos do usuário.
using CorviCode.Tui.State;
using Cst = Contracts.Constants.Constants;

namespace CorviCode.Tui.Views;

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
        for (var index = 0; index < messages.Count; index++)
        {
            var message = messages[index];

            // Espaçamento vertical antes de um novo turno do usuário.
            if (index > 0 && message.Role == ChatRole.User)
            {
                lines.Add(new ChatLine(string.Empty, ChatLineKind.Empty, string.Empty));
            }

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