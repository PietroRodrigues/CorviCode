// Ações do redutor de sessão, equivalentes a SessionAction de
// src/Tui/src/state/reducers.ts.
// Origem: redutor puro da TUI OpenTUI.
// Finalidade: entradas tipadas que o SessionReducer aplica ao SessionState.
namespace CorviCode.Tui.State;

public abstract record SessionAction;

public sealed record SubmitAction(string CorrelationId, string Text) : SessionAction;

public sealed record StreamDeltaAction(string CorrelationId, string Text) : SessionAction;

public sealed record StreamFinalAction(string CorrelationId) : SessionAction;

public sealed record CancelAction(string? CorrelationId) : SessionAction;

public sealed record DecisionAction(string ToolRequestId) : SessionAction;

public sealed record ClearAction : SessionAction;

public sealed record SessionSwitchAction(string CorrelationId, string SessionId) : SessionAction;

public sealed record StatusAction(string Status) : SessionAction;

public sealed record SystemAction(string Message) : SessionAction;