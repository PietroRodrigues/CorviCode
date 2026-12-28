// RF-04 (+ RNF-08 fundida): roteamento de eventos do Core para o SessionStore,
// descarte seguro de eventos malformados e marshalling via Dispatcher.
// Espelho comportamental de git show a6574da (BT-09).
using Contracts.Models;
using Contracts.Protocol;
using Cst = Contracts.Constants.Constants;
using CorviCode.Tui.Services;
using CorviCode.Tui.State;
using Xunit;

namespace Host.Tests;

public class TuiEventSinkTests
{
    private static (TuiEventSink Sink, SessionStore Store) CreateSink(
        string correlationId = "c1")
    {
        var store = new SessionStore();
        var sink = new TuiEventSink
        {
            ByCorrelation = id => id == correlationId ? store : null,
            BySession = id => null
        };
        return (sink, store);
    }

    private static void StartTurn(SessionStore store, string correlationId) =>
        store.Dispatch(new SubmitAction(correlationId, "oi"));

    [Fact]
    public async Task StreamDelta_AcrescentaNoTurnoAtivo()
    {
        var (sink, store) = CreateSink();
        StartTurn(store, "c1");

        await sink.PublishAsync(EventTypes.StreamDelta, new StreamDelta("mundo"), "c1");

        Assert.EndsWith("mundo", store.Messages[^1].Text, StringComparison.Ordinal);
        Assert.True(store.Messages[^1].Streaming);
    }

    [Fact]
    public async Task StreamDelta_CorrelationEstranha_Ignorado()
    {
        var (sink, store) = CreateSink();
        StartTurn(store, "c1");
        var before = store.State;

        await sink.PublishAsync(EventTypes.StreamDelta, new StreamDelta("fantasma"), "outro");

        Assert.Same(before, store.State);
    }

    [Fact]
    public async Task StreamDelta_Vazio_NaoAlteraEstado()
    {
        var (sink, store) = CreateSink();
        StartTurn(store, "c1");
        var before = store.State;

        await sink.PublishAsync(EventTypes.StreamDelta, new StreamDelta(string.Empty), "c1");

        Assert.Same(before, store.State);
    }

    [Fact]
    public async Task StreamDeltaFinal_FechaBolhaEStatus()
    {
        var (sink, store) = CreateSink();
        StartTurn(store, "c1");

        await sink.PublishAsync(
            EventTypes.StreamDelta,
            new StreamDelta("fim", Final: true),
            "c1");

        var last = store.Messages[^1];
        Assert.False(last.Streaming);
        Assert.Equal(Cst.TuiStatus.Ready, store.State.Status);
        Assert.Null(store.ActiveRequest);
    }

    [Fact]
    public async Task SessionSnapshot_RoteadoPorSessao()
    {
        var store = new SessionStore();
        var snapshot = Contracts.Models.SessionSnapshot.Create("s1", "m1", "a1", "/w", "b1");
        var sink = new TuiEventSink
        {
            BySession = id => id == "s1" ? store : null
        };

        await sink.PublishAsync(EventTypes.SessionSnapshot, new SessionSnapshotEvent(snapshot));

        Assert.Equal("s1", store.State.Session.SessionId);
        Assert.Equal("m1", store.State.Session.Model);
    }

    [Fact]
    public async Task ContextMetrics_AtualizaUsoEPercent()
    {
        var (sink, store) = CreateSink();

        await sink.PublishAsync(
            EventTypes.ContextMetrics,
            new Contracts.Models.ContextUsage(10, 100, 10.6),
            "c1");

        Assert.Equal(10, store.State.Context.Used);
        Assert.Equal(11, store.State.Context.Percent);
    }

    [Fact]
    public async Task ToolRequest_ComDecisao_PendenciaEStatus()
    {
        var (sink, store) = CreateSink();
        StartTurn(store, "c1");

        await sink.PublishAsync(
            EventTypes.ToolRequest,
            new ToolRequest("t1", "edit_file", "{}", "Write", RequiresDecision: true),
            "c1");

        Assert.NotNull(store.State.PendingToolRequest);
        Assert.Equal("t1", store.State.PendingToolRequest!.Id);
        Assert.Contains(Cst.TuiStatus.Approval, store.State.Status, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ToolRequest_SemDecisao_StatusDeFerramenta()
    {
        var (sink, store) = CreateSink();
        StartTurn(store, "c1");

        await sink.PublishAsync(
            EventTypes.ToolRequest,
            new ToolRequest("t2", "read_file", "{}", "ReadOnly", RequiresDecision: false),
            "c1");

        Assert.Null(store.State.PendingToolRequest);
        Assert.Contains(Cst.TuiStatus.Tool, store.State.Status, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ToolResult_LimpaPendenciaCorrespondente()
    {
        var (sink, store) = CreateSink();
        StartTurn(store, "c1");
        await sink.PublishAsync(
            EventTypes.ToolRequest,
            new ToolRequest("t3", "edit_file", "{}", "Write", true),
            "c1");

        await sink.PublishAsync(
            EventTypes.ToolResult,
            new ToolResult("t3", "edit_file", Ok: true, "ok"),
            "c1");

        Assert.Null(store.State.PendingToolRequest);
        Assert.Contains(Cst.TuiStatus.ToolDone, store.State.Status, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ErrorEvent_BolhaSystemEStatusErro()
    {
        var (sink, store) = CreateSink();
        StartTurn(store, "c1");

        await sink.PublishAsync(
            EventTypes.ErrorEvent,
            new ErrorInfo("llm_failure", "explodiu"),
            "c1");

        Assert.Equal(Cst.TuiStatus.Error, store.State.Status);
        Assert.Contains(
            store.Messages,
            message => message.Role == ChatRole.System && message.Text.Contains("explodiu", StringComparison.Ordinal));
    }

    [Fact]
    public async Task EventoDesconhecido_DescartadoSemLancar()
    {
        var (sink, store) = CreateSink();
        var before = store.State;

        await sink.PublishAsync("tipo_inexistente", new { Algo = 1 }, "c1");

        Assert.Same(before, store.State);
    }

    [Fact]
    public async Task PayloadTipoErrado_DescartadoSemLancar()
    {
        var (sink, store) = CreateSink();
        var before = store.State;

        await sink.PublishAsync(EventTypes.StreamDelta, "texto solto", "c1");

        Assert.Same(before, store.State);
    }

    [Fact]
    public async Task ResolverQueLanca_NaoSobeParaOrquestrador()
    {
        var store = new SessionStore();
        var sink = new TuiEventSink
        {
            ByCorrelation = _ => throw new InvalidOperationException("falha simulada")
        };

        // Nunca deve lançar: a CLI/TUI não derruba o orquestrador.
        await sink.PublishAsync(EventTypes.StreamDelta, new StreamDelta("x"), "c1");
        Assert.Empty(store.Messages);
    }

    [Fact]
    public async Task Dispatcher_MarshallingNaoExecutaNaHora()
    {
        var (sink, store) = CreateSink();
        StartTurn(store, "c1");

        var queue = new List<Action>();
        sink.Dispatcher = action => queue.Add(action);

        await sink.PublishAsync(EventTypes.StreamDelta, new StreamDelta("lazy"), "c1");

        // Sem flush, o estado não mudou (ação apenas enfileirada).
        Assert.DoesNotContain("lazy", store.Messages[^1].Text, StringComparison.Ordinal);
        Assert.Single(queue);

        foreach (var action in queue)
        {
            action();
        }

        Assert.EndsWith("lazy", store.Messages[^1].Text, StringComparison.Ordinal);
    }

    // ------------------------------------------------- diagnóstico (FIX_TUI)

    [Fact]
    public async Task StreamDelta_TraceUnicoDaPrimeiraChegadaAteFinal()
    {
        var (sink, store) = CreateSink();
        StartTurn(store, "c1");
        var lines = new List<string>();
        sink.Trace = lines.Add;

        await sink.PublishAsync(EventTypes.StreamDelta, new StreamDelta("a"), "c1");
        await sink.PublishAsync(EventTypes.StreamDelta, new StreamDelta("b"), "c1");
        await sink.PublishAsync(
            EventTypes.StreamDelta,
            new StreamDelta(string.Empty, Final: true),
            "c1");

        Assert.Contains(lines, line => line.Contains("sink-first-delta", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("sink-final", StringComparison.Ordinal));
        Assert.Single(lines, line => line.Contains("sink-first-delta", StringComparison.Ordinal));

        // Novo turno com o mesmo id: a marcação foi removida no final anterior.
        await sink.PublishAsync(EventTypes.StreamDelta, new StreamDelta("c"), "c1");
        Assert.Equal(
            2,
            lines.Count(line => line.Contains("sink-first-delta", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task ErrorEventEToolRequest_SaoRastreados()
    {
        var (sink, store) = CreateSink();
        StartTurn(store, "c1");
        var lines = new List<string>();
        sink.Trace = lines.Add;

        await sink.PublishAsync(
            EventTypes.ErrorEvent,
            new ErrorInfo("llm_failure", "explodiu"),
            "c1");
        await sink.PublishAsync(
            EventTypes.ToolRequest,
            new ToolRequest("t1", "edit_file", "{}", "Write", RequiresDecision: true),
            "c1");

        Assert.Contains(lines, line => line.Contains("sink-error", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("sink-tool-request", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ResolverQueLanca_DescarteRastreadoNoTrace()
    {
        var store = new SessionStore();
        var lines = new List<string>();
        var sink = new TuiEventSink
        {
            ByCorrelation = _ => throw new InvalidOperationException("falha simulada"),
            Trace = lines.Add
        };

        await sink.PublishAsync(EventTypes.StreamDelta, new StreamDelta("x"), "c1");

        // O descarte continua silencioso para o orquestrador, mas visível no trace.
        Assert.Contains(
            lines,
            line => line.Contains("sink-drop", StringComparison.Ordinal) &&
                    line.Contains("InvalidOperationException", StringComparison.Ordinal));
        Assert.Empty(store.Messages);
    }

    [Fact]
    public async Task TraceQueLanca_NaoSobeParaOrquestrador()
    {
        var (sink, store) = CreateSink();
        StartTurn(store, "c1");
        sink.Trace = _ => throw new InvalidOperationException("trace quebrado");

        await sink.PublishAsync(EventTypes.StreamDelta, new StreamDelta("ok"), "c1");

        // Roteamento normal apesar do trace falho.
        Assert.EndsWith("ok", store.Messages[^1].Text, StringComparison.Ordinal);
    }
}