// Regressão de concorrência e ciclo de vida (FIX_TUI_Cont §4/§6, cenários
// A/B/E do §7). Testa os comportamentos observáveis nos níveis que a
// arquitetura expõe: TuiEventSink (roteamento + marshalling via Dispatcher)
// e SessionStore (consumo serial, como na thread de UI real).
//
// Limitação registrada (doc §9 — informar o que não puder ser executado):
// TuiApplication é sealed, com TurnService concreto e driver de terminal
// real, e seus membros (_stores/_correlations/_turns, InvokeFromBackground,
// flag de shutdown) são privados — os fluxos de renomeação e doctor backend
// usam exatamente o mesmo fio testado aqui (Dispatcher → fila → dreno na
// thread de UI); a verificação ponta a ponta desses dois fluxos fica no
// harness manual Tui.Bench (Etapa 6), sem refatorar a produção para testar.
//
// Sincronização determinística: TaskCompletionSource e filas — nenhum
// Task.Delay para reproduzir corridas.
using System.Collections.Concurrent;
using Contracts.Models;
using Contracts.Protocol;
using CorviCode.Tui.Services;
using CorviCode.Tui.State;
using Xunit;

namespace Host.Tests;

public class TuiConcurrencyTests
{
    // ---------------------------------------------------- cenário A (doc §7)

    [Fact]
    public async Task CenarioA_OperacaoConcluiEmThreadSecundaria_AtualizacaoSoViaDispatcher()
    {
        var store = new SessionStore();
        store.Dispatch(new SubmitAction("c1", "olá"));
        var antes = store.State;

        var gate = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var filaUi = new ConcurrentQueue<Action>();
        var sink = new TuiEventSink
        {
            ByCorrelation = id => id == "c1" ? store : null,
            BySession = _ => null,
            Dispatcher = action => filaUi.Enqueue(action)
        };

        // Trabalho assíncrono (StartDetached) conclui em thread secundária.
        var worker = Task.Run(async () =>
        {
            await gate.Task;
            await sink.PublishAsync(
                EventTypes.StreamDelta, new StreamDelta("resposta"), "c1");
        });

        gate.SetResult();
        await worker;

        // Nada de view/estado tocado fora do dreno: a atualização foi apenas
        // encaminhada ao dispatcher (Application.Invoke na TUI real).
        Assert.False(filaUi.IsEmpty);
        Assert.Same(antes, store.State);

        // Dreno na "thread de UI": só então o estado muda.
        while (filaUi.TryDequeue(out var action))
        {
            action();
        }

        Assert.EndsWith("resposta", store.Messages[^1].Text, StringComparison.Ordinal);
        Assert.True(store.Messages[^1].Streaming);
    }

    // ---------------------------------------------------- cenário B (doc §7)

    [Fact]
    public async Task CenarioB_TurnosRegistradosCanceladosEFinalizadosConcorrentemente_EstadoConsistenteSemExcecoes()
    {
        const int producers = 6;
        const int turnsPerProducer = 20;
        const int fragmentsPerTurn = 5;

        // Mapa de correlações segue o padrão da TUI pós-Correção 2
        // (ConcurrentDictionary, como _correlations): registro, consulta e
        // remoção simultâneos por threads diferentes.
        var correlations =
            new ConcurrentDictionary<string, SessionStore>(StringComparer.Ordinal);
        var stores = Enumerable.Range(0, producers)
            .Select(_ => new SessionStore())
            .ToList();

        // Fila da "thread de UI": a TUI real aplica todas as ações do store
        // serialmente via Application.Invoke — o dreno abaixo é serial.
        var filaUi = new ConcurrentQueue<Action>();
        var drops = new List<string>();
        var sink = new TuiEventSink
        {
            ByCorrelation = id =>
                correlations.TryGetValue(id, out var store) ? store : null,
            BySession = _ => null,
            Dispatcher = action => filaUi.Enqueue(action),
            Trace = message => { lock (drops) { drops.Add(message); } }
        };

        var workers = Enumerable.Range(0, producers).Select(t => Task.Run(async () =>
        {
            var store = stores[t];
            for (var i = 0; i < turnsPerProducer; i++)
            {
                var cid = $"t{t}-{i}";

                // Registro do turno (OnSubmitted) e submit serializado na fila.
                correlations[cid] = store;
                filaUi.Enqueue(() => store.Dispatch(new SubmitAction(cid, $"prompt {i}")));

                for (var f = 0; f < fragmentsPerTurn; f++)
                {
                    await sink.PublishAsync(
                        EventTypes.StreamDelta, new StreamDelta($"f{t}{i}{f}"), cid);
                }

                // Metade dos turnos é cancelada antes do final: cancelamento ×
                // finalização concorrentes (CancelCurrentTurn × RunTurnAsync).
                if (i % 2 == 0)
                {
                    filaUi.Enqueue(() => store.Dispatch(new CancelAction(cid)));
                }

                await sink.PublishAsync(
                    EventTypes.StreamDelta,
                    new StreamDelta(string.Empty, Final: true),
                    cid);

                // RunTurnAsync finally: remoção da correlação em paralelo aos
                // registros/consultas das demais threads.
                correlations.TryRemove(cid, out _);
            }
        })).ToArray();

        // Nenhuma exceção de concorrência pode vazar dos produtores.
        await Task.WhenAll(workers);

        // Dreno serial (papel da thread de UI).
        while (filaUi.TryDequeue(out var action))
        {
            action();
        }

        // O sink nunca descartou evento por falha (sink-drop é rastreado).
        Assert.DoesNotContain(
            drops, line => line.Contains("sink-drop", StringComparison.Ordinal));

        // Todos os turnos foram concluídos/encerrados de forma consistente.
        Assert.True(correlations.IsEmpty);
        foreach (var store in stores)
        {
            Assert.False(store.Busy);
            Assert.Empty(store.State.AwaitingDone);
            Assert.Empty(store.State.Cancelled);
            Assert.DoesNotContain(store.State.Messages, message => message.Streaming);
        }
    }

    // ---------------------------------------------------- cenário D (doc §7)

    [Fact]
    public async Task CenarioD_EventoDeOutraSessao_NaoCorrompeEstado()
    {
        var store1 = new SessionStore();
        var store2 = new SessionStore();
        store1.Dispatch(new SubmitAction("c1", "um"));
        store2.Dispatch(new SubmitAction("c2", "dois"));

        var sink = new TuiEventSink
        {
            ByCorrelation = id => id switch
            {
                "c1" => store1,
                "c2" => store2,
                _ => null
            },
            BySession = _ => null
        };

        await sink.PublishAsync(EventTypes.StreamDelta, new StreamDelta("X"), "c2");
        await sink.PublishAsync(EventTypes.ErrorEvent, new ErrorInfo("c3", "fantasma"), "c3");

        // Sessão 1 intocada; correlação desconhecida descartada sem lançar.
        Assert.Equal(string.Empty, store1.Messages[^1].Text);
        Assert.Equal("X", store2.Messages[^1].Text);
        Assert.DoesNotContain(store1.Messages, message =>
            message.Text.Contains("fantasma", StringComparison.Ordinal));
    }

    // ---------------------------------------------------- cenário E (doc §7)

    [Fact]
    public async Task CenarioE_AposEncerramento_ResolvidoresDesligados_EventosAtrasadosDescartadosSemLancar()
    {
        var store = new SessionStore();
        store.Dispatch(new SubmitAction("c1", "olá"));

        var snapshot = SessionSnapshot.Create("s1", "m1", "a1", "/w", "b1");
        var sink = new TuiEventSink
        {
            ByCorrelation = id => id == "c1" ? store : null,
            BySession = _ => null,
            Dispatcher = action => action()
        };

        await sink.PublishAsync(
            EventTypes.StreamDelta, new StreamDelta("parcial"), "c1");
        var aposPrimeiroDelta = store.State;

        // TuiApplication.RunAsync (finally): desliga dispatcher e resolvidores
        // antes do dispose — eventos atrasados do Core não têm para onde ir.
        sink.Dispatcher = null;
        sink.ByCorrelation = null;
        sink.BySession = null;

        // Eventos atrasados chegam após o início do encerramento: descartados
        // sem exceção e sem tocar no estado (nenhuma view atualizada).
        await sink.PublishAsync(
            EventTypes.StreamDelta, new StreamDelta("atrasado"), "c1");
        await sink.PublishAsync(
            EventTypes.StreamDelta, new StreamDelta(string.Empty, Final: true), "c1");
        await sink.PublishAsync(
            EventTypes.ErrorEvent, new ErrorInfo("llm_failure", "tarde"), "c1");
        await sink.PublishAsync(
            EventTypes.SessionSnapshot, new SessionSnapshotEvent(snapshot), string.Empty);

        Assert.Same(aposPrimeiroDelta, store.State);
    }
}