// Ações do redutor de sessão, equivalentes a SessionAction de
// src/Tui/src/state/reducers.ts.
// Origem: redutor puro da TUI OpenTUI.
// Finalidade: entradas tipadas que o SessionReducer aplica ao SessionState.
using Contracts.Models;

namespace CorviCode.Tui.State;

public abstract record SessionAction;

public sealed record SubmitAction(
    string CorrelationId,
    string Text,
    long StartedAtTicks = 0) : SessionAction;

public sealed record StreamDeltaAction(string CorrelationId, string Text) : SessionAction;

public sealed record StreamFinalAction(
    string CorrelationId,
    long FinishedAtTicks = 0) : SessionAction;

public sealed record CancelAction(string? CorrelationId) : SessionAction;

public sealed record DecisionAction(string ToolRequestId) : SessionAction;

public sealed record ClearAction : SessionAction;

public sealed record SessionSwitchAction(string CorrelationId, string SessionId) : SessionAction;

public sealed record StatusAction(string Status) : SessionAction;

public sealed record SystemAction(string Message) : SessionAction;

/// <summary>Snapshot publicado pelo orquestrador (abertura/troca/fim de turno).</summary>
public sealed record SnapshotAction(SessionSnapshot Snapshot) : SessionAction;

/// <summary>
/// Semeadura de informações reais da sessão (modelo/agente) ao criar a aba,
/// antes do primeiro snapshot chegar: um store novo começa com "…" e daria a
/// impressão de desconexão no hint do prompt (FIX_TUI: a informação exibida
/// deve ser real desde a abertura da aba).
/// </summary>
public sealed record SessionInfoAction(
    string SessionId,
    string Model,
    string Agent,
    string Cwd = "",
    string Branch = "") : SessionAction;

/// <summary>Métrica de contexto (context_metrics): usado/limite/percentual.</summary>
public sealed record ContextAction(int Used, int Limit, double Percent) : SessionAction;

/// <summary>Ferramenta solicitada pelo modelo (tool_request).</summary>
public sealed record ToolRequestAction(string CorrelationId, PendingToolRequest Request)
    : SessionAction;

/// <summary>Resultado de ferramenta executada (tool_result).</summary>
public sealed record ToolResultAction(
    string CorrelationId,
    string ToolRequestId,
    string Name,
    bool Ok,
    string Text) : SessionAction;

/// <summary>Erro do host/orquestrador (error_event).</summary>
public sealed record ErrorAction(string CorrelationId, string Code, string Message)
    : SessionAction;