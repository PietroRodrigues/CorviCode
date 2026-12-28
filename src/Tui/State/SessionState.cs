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
/// <param name="Risk">
/// Risco real informado pelo Core (<c>ToolRisk.ToString()</c>: ReadOnly/Write/Shell) —
/// BT-10: o rótulo de risco vem daqui, não de heurística sobre o nome.
/// </param>
public sealed record PendingToolRequest(
    string Id,
    string Name,
    string Input,
    bool RequiresDecision,
    string Risk = "");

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
    int? TurnStartTokens = null,
    // Verdadeiro quando o primeiro snapshot do orquestrador já foi aplicado:
    // a sessão está carregada e reativar a aba não deve reexibir
    // "carregando sessão…" (FIX_TUI: o status reflete o estado real).
    bool Initialized = false)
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