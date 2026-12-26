// Estado da sessão, equivalente a SessionState/SessionInfo/ContextUsage de
// src/Tui/src/state/reducers.ts.
// Origem: redutor puro da TUI OpenTUI.
// Finalidade: retrato imutável do estado exibido pela UI.
using Cst = Contracts.Constants.Constants;

namespace CorviCode.Tui.State;

public sealed record SessionInfo(
    string Model,
    string Agent,
    string SessionId,
    string Cwd,
    string Branch);

public sealed record ContextUsage(int Used, int Limit, int Percent);

/// <summary>Ferramenta aguardando decisão do usuário (tool_request).</summary>
public sealed record PendingToolRequest(
    string Id,
    string Name,
    string Input,
    bool RequiresDecision);

public sealed record SessionState(
    IReadOnlyList<ChatMessage> Messages,
    ContextUsage Context,
    SessionInfo Session,
    string Status,
    string? ActiveCorrelationId,
    IReadOnlyList<string> AwaitingDone,
    IReadOnlyList<string> Cancelled,
    PendingToolRequest? PendingToolRequest,
    long? TurnStartedAtTicks = null,
    int? TurnStartTokens = null)
{
    public static SessionState Initial { get; } = new(
        [],
        new ContextUsage(0, Cst.Limits.ContextWindowTokens, 0),
        new SessionInfo(
            Cst.TuiText.Ellipsis,
            Cst.TuiText.Ellipsis,
            Cst.TuiText.Ellipsis,
            Cst.TuiText.Ellipsis,
            Cst.TuiText.Ellipsis),
        Cst.TuiStatus.Connecting,
        null,
        [],
        [],
        null);

    public bool Busy => ActiveCorrelationId is not null;

    public bool IsActive(string correlationId) => ActiveCorrelationId == correlationId;

    public bool IsAwaitingDone(string correlationId) => AwaitingDone.Contains(correlationId);
}