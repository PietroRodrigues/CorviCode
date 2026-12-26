// Mensagem do chat, equivalente ao ChatMessage de src/Tui/src/state/reducers.ts.
// Origem: redutor puro da TUI OpenTUI.
// Finalidade: representar uma linha da conversa sem depender de UI.
namespace CorviCode.Tui.State;

public enum ChatRole
{
    User,
    Assistant,
    System,
    Thought,
    Tool
}

public sealed record ChatMessage(
    string Id,
    ChatRole Role,
    string Text,
    bool Streaming = false,
    string? Name = null,
    bool? Ok = null,
    string? Metrics = null)
{
    public ChatMessage WithText(string text) => this with { Text = text };

    public ChatMessage WithStreaming(bool streaming) => this with { Streaming = streaming };
}