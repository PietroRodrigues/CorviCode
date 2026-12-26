// Área rolável do chat: mensagens em texto com prefixo de papel.
// Origem: ChatView.tsx da TUI OpenTUI.
// Finalidade: exibir SessionState.Messages; formatação é apresentação, não lógica.
using CorviCode.Tui.App;
using CorviCode.Tui.State;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;
using Cst = Contracts.Constants.Constants;

namespace CorviCode.Tui.Views;

public sealed class ChatView : View
{
    // TextView está obsoleto na v2 (sugerem tui-cs/Editor), mas é o controle
    // embutido para área rolável de somente leitura; a migração para
    // EditorView fica para um passo futuro, se necessário.
#pragma warning disable CS0618
    private readonly TextView _transcript = new()
    {
        X = Pos.Absolute(0),
        Y = Pos.Absolute(0),
        Width = Dim.Fill(),
        Height = Dim.Fill(),
        Multiline = true,
        WordWrap = true,
        ScrollBars = true,
        ReadOnly = true,
        CanFocus = true
    };
#pragma warning restore CS0618

    public ChatView()
    {
        Theme.Apply(_transcript);
        Add(_transcript);
    }

    public void SetMessages(IReadOnlyList<ChatMessage> messages) =>
        _transcript.Text = string.Join(Environment.NewLine, messages.Select(Render));

    private static string Render(ChatMessage message)
    {
        var prefix = message.Role switch
        {
            ChatRole.User => Cst.TuiRoles.User,
            ChatRole.Assistant => Cst.TuiRoles.Assistant,
            ChatRole.System => Cst.TuiRoles.System,
            ChatRole.Thought => Cst.TuiRoles.Thought,
            _ => message.Name ?? Cst.TuiRoles.ToolFallback
        };

        var streaming = message.Streaming ? Cst.TuiText.StreamingSuffix : string.Empty;
        return $"{prefix}: {message.Text}{streaming}";
    }
}