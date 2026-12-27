// Store da sessão, equivalente a src/Tui/src/state/sessionStore.ts.
// Origem: store reativo da TUI OpenTUI (sem Solid: usa evento + snapshot).
// Finalidade: expor o estado corrente e despachar ações no redutor puro;
// a UI assina StateChanged e relê State.
namespace CorviCode.Tui.State;

public sealed class SessionStore
{
    private SessionState _state = SessionState.Initial;

    public event Action<SessionState>? StateChanged;

    public SessionState State => _state;

    public IReadOnlyList<ChatMessage> Messages => _state.Messages;

    public bool Busy => _state.Busy;

    public string? ActiveRequest => _state.ActiveCorrelationId;

    public void Dispatch(SessionAction action)
    {
        var next = SessionReducer.Reduce(_state, action);
        if (ReferenceEquals(next, _state))
        {
            return;
        }

        _state = next;
        StateChanged?.Invoke(_state);
    }

    public void ReplaceState(SessionState state)
    {
        _state = state;
        StateChanged?.Invoke(_state);
    }

    public bool IsActive(string correlationId) => _state.IsActive(correlationId);

    public bool IsAwaitingDone(string correlationId) => _state.IsAwaitingDone(correlationId);
}
