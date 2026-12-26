// Redutor puro da sessão, equivalente a src/Tui/src/state/reducers.ts.
// Origem: redutor puro da TUI OpenTUI (sem Solid, sem transporte, sem UI).
// Finalidade: receber ações e devolver um novo SessionState imutável.
namespace CorviCode.Tui.State;

public static class SessionReducer
{
    public static SessionState Reduce(SessionState state, SessionAction action) => action switch
    {
        SubmitAction submit => Submit(state, submit),
        StreamDeltaAction delta => AppendDelta(state, delta),
        StreamFinalAction final => Finish(state, final.CorrelationId),
        CancelAction cancel => Cancel(state, cancel.CorrelationId),
        ClearAction => state with { Messages = [], Status = "pronto" },
        StatusAction status => state with { Status = status.Status },
        SystemAction system => state with
        {
            Messages = [.. state.Messages, NewMessage(ChatRole.System, system.Message)]
        },
        _ => state
    };

    private static SessionState Submit(SessionState state, SubmitAction action)
    {
        var userMessage = NewMessage(ChatRole.User, action.Text);
        var assistant = new ChatMessage(
            AssistantId(action.CorrelationId),
            ChatRole.Assistant,
            string.Empty,
            Streaming: true);

        return state with
        {
            Messages = [.. state.Messages, userMessage, assistant],
            ActiveCorrelationId = action.CorrelationId,
            AwaitingDone = [.. state.AwaitingDone, action.CorrelationId],
            Status = "pensando…"
        };
    }

    private static SessionState AppendDelta(SessionState state, StreamDeltaAction action)
    {
        if (state.ActiveCorrelationId != action.CorrelationId)
        {
            return state;
        }

        var id = AssistantId(action.CorrelationId);
        var messages = state.Messages
            .Select(message =>
                message.Id == id ? message.WithText(message.Text + action.Text) : message)
            .ToList();

        return state with { Messages = messages };
    }

    private static SessionState Finish(SessionState state, string correlationId)
    {
        var id = AssistantId(correlationId);
        var messages = state.Messages
            .Select(message =>
                message.Id == id ? message.WithStreaming(false) : message)
            .ToList();

        var awaitingDone = state.AwaitingDone.Where(item => item != correlationId).ToList();
        var activeCorrelationId =
            state.ActiveCorrelationId == correlationId ? null : state.ActiveCorrelationId;
        var idle = activeCorrelationId is null && awaitingDone.Count == 0;

        return state with
        {
            Messages = messages,
            AwaitingDone = awaitingDone,
            ActiveCorrelationId = activeCorrelationId,
            Status = idle && state.Status != "erro" ? "pronto" : state.Status
        };
    }

    private static SessionState Cancel(SessionState state, string? correlationId)
    {
        if (correlationId is null)
        {
            return state with { ActiveCorrelationId = null, Status = "pronto" };
        }

        var id = AssistantId(correlationId);
        var messages = state.Messages
            .Select(message =>
                message.Id == id
                    ? message with { Streaming = false, Text = $"{message.Text}\n\n[cancelado]" }
                    : message)
            .ToList();

        var awaitingDone = state.AwaitingDone.Where(item => item != correlationId).ToList();
        var activeCorrelationId =
            state.ActiveCorrelationId == correlationId ? null : state.ActiveCorrelationId;

        return state with
        {
            Messages = messages,
            AwaitingDone = awaitingDone,
            ActiveCorrelationId = activeCorrelationId,
            Status = "cancelado"
        };
    }

    private static ChatMessage NewMessage(ChatRole role, string text) =>
        new($"{role.ToString().ToLowerInvariant()}-{Guid.NewGuid()}", role, text);

    private static string AssistantId(string correlationId) => $"assistant-{correlationId}";
}