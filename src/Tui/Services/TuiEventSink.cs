// Sink de eventos da TUI (RF-04): recebe as publicações do orquestrador
// (IEventSink) e as converte em ações do SessionStore, com marshalling
// opcional (Dispatcher) para a thread de UI — RNF-08 fundida aqui.
// Port de git show a6574da:src/Tui.TerminalGui/Services/TuiEventSink.cs.
// Origem: mapeamento de EventTypes/payloads de Contracts.Protocol.
// Finalidade: ponte unidirecional Core -> estado da UI; falhas nunca sobem.
// Diagnóstico (FIX_TUI Etapa 5): eventos descartados são rastreados via
// Trace (nunca silenciosos) e a chegada de stream_delta/final é carimbada
// para separar o tempo de geração do tempo de apresentação.
using System.Collections.Concurrent;
using Contracts.Models;
using Contracts.Protocol;
using Core.Abstractions;
using CorviCode.Tui.State;

namespace CorviCode.Tui.Services;

public sealed class TuiEventSink : IEventSink
{
    /// <summary>Resolve a sessão dona de um correlationId (turnos/init/clear).</summary>
    public Func<string, SessionStore?>? ByCorrelation { get; set; }

    /// <summary>Resolve a store de um sessionId (eventos de snapshot).</summary>
    public Func<string, SessionStore?>? BySession { get; set; }

    /// <summary>Marshalling para a UI (Application.Invoke); null executa direto.</summary>
    public Action<Action>? Dispatcher { get; set; }

    /// <summary>
    /// Rastreio best-effort (log do host); null desativa. Nunca lança:
    /// diagnóstico jamais derruba o orquestrador.
    /// </summary>
    public Action<string>? Trace { get; set; }

    // Primeiras chegadas por turno (uma linha cada): evidência de que o
    // Core publicou o delta/final independentemente da UI as processar.
    private readonly ConcurrentDictionary<string, byte> _firstDeltaSeen = new(StringComparer.Ordinal);

    public Task PublishAsync<T>(
        string type,
        T payload,
        string correlationId = "",
        CancellationToken cancellationToken = default)
    {
        try
        {
            var line = TraceLine(type, payload, correlationId);
            if (line is not null)
            {
                SafeTrace(line);
            }

            Route(type, payload, correlationId);
        }
        catch (Exception exception)
        {
            // A TUI nunca derruba o orquestrador: evento malformado é descartado,
            // mas o descarte fica rastreado (FIX_TUI: sem catch silencioso).
            SafeTrace($"sink-drop type={type} cid={correlationId} " +
                      $"err={exception.GetType().Name}: {exception.Message}");
        }

        return Task.CompletedTask;
    }

    private static string? TraceLine<T>(string type, T payload, string correlationId) => type switch
    {
        EventTypes.SessionSnapshot when payload is SessionSnapshotEvent snapshot =>
            $"sink-snapshot session={snapshot.Session.Id}",

        EventTypes.StreamDelta when payload is StreamDelta delta && delta.Final =>
            $"sink-final cid={correlationId}",

        EventTypes.StreamDelta when payload is StreamDelta delta && delta.Text.Length > 0 =>
            null, // primeira chegada coberta por FirstDeltaTraced (evita ruído por fragmento)

        EventTypes.ErrorEvent when payload is ErrorInfo error =>
            $"sink-error cid={correlationId} code={error.Code} msg={error.Message}",

        EventTypes.ToolRequest when payload is ToolRequest request =>
            $"sink-tool-request cid={correlationId} tool={request.Name} id={request.ToolRequestId}",

        _ => null
    };

    /// <summary>
    /// Carimba a primeira chegada de fragmento de cada turno (uma linha por
    /// correlationId): separa "Core publicou" de "UI apresentou".
    /// </summary>
    private void TraceFirstDelta(string correlationId)
    {
        if (_firstDeltaSeen.TryAdd(correlationId, 0))
        {
            SafeTrace($"sink-first-delta cid={correlationId}");
        }
    }

    private void SafeTrace(string message)
    {
        try
        {
            Trace?.Invoke(message);
        }
        catch
        {
            // Rastreio é best-effort.
        }
    }

    private void Route<T>(string type, T payload, string correlationId)
    {
        switch (type)
        {
            case EventTypes.SessionSnapshot when payload is SessionSnapshotEvent snapshot:
                Dispatch(
                    BySession?.Invoke(snapshot.Session.Id),
                    new SnapshotAction(snapshot.Session));
                break;

            case EventTypes.StreamDelta when payload is StreamDelta delta:
                if (delta.Final)
                {
                    _firstDeltaSeen.TryRemove(correlationId, out _);
                    Dispatch(
                        ByCorrelation?.Invoke(correlationId),
                        new StreamFinalAction(correlationId, DateTimeOffset.UtcNow.UtcTicks));
                }
                else if (delta.Text.Length > 0)
                {
                    TraceFirstDelta(correlationId);
                    Dispatch(
                        ByCorrelation?.Invoke(correlationId),
                        new StreamDeltaAction(correlationId, delta.Text));
                }

                break;

            case EventTypes.ContextMetrics when payload is Contracts.Models.ContextUsage usage:
                Dispatch(
                    ByCorrelation?.Invoke(correlationId),
                    new ContextAction(usage.Used, usage.Limit, usage.Percent));
                break;

            case EventTypes.ToolRequest when payload is ToolRequest request:
                Dispatch(
                    ByCorrelation?.Invoke(correlationId),
                    new ToolRequestAction(
                        correlationId,
                        new PendingToolRequest(
                            request.ToolRequestId,
                            request.Name,
                            request.Input,
                            request.RequiresDecision,
                            request.Risk)));
                break;

            case EventTypes.ToolResult when payload is ToolResult result:
                Dispatch(
                    ByCorrelation?.Invoke(correlationId),
                    new ToolResultAction(
                        correlationId,
                        result.ToolRequestId,
                        result.Name,
                        result.Ok,
                        result.Text));
                break;

            case EventTypes.ErrorEvent when payload is ErrorInfo error:
                Dispatch(
                    ByCorrelation?.Invoke(correlationId),
                    new ErrorAction(correlationId, error.Code, error.Message));
                break;

            // ModelSwitched/SessionList/ModelList são cobertos pelo snapshot
            // seguinte ou pelas chamadas diretas do TurnService.
        }
    }

    private void Dispatch(SessionStore? store, SessionAction action)
    {
        if (store is null)
        {
            return;
        }

        if (Dispatcher is not null)
        {
            Dispatcher(() => store.Dispatch(action));
        }
        else
        {
            store.Dispatch(action);
        }
    }
}