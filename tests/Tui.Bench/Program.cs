// Tui.Bench — Fase 0 do docs/FIX_TUI.md (baseline e instrumentação).
//
// Reproduz o pipeline REAL da TUI sem driver de terminal:
//   Ollama -> AgentOrchestrator -> TuiEventSink -> SessionStore -> render completo
// medindo separadamente o tempo de GERAÇÃO (eventos do Core) e o tempo de
// APRESENTAÇÃO (reducer + ChatFormatter.Format por evento, como RenderSession).
//
// Modos:
//   pipeline (padrão): pipeline completo da TUI.
//   raw: OllamaProvider.StreamAsync direto (teto de geração; base da comparação CLI).
//
// Uso:
//   dotnet run --project tests/Tui.Bench -- [opções]
//     --mode pipeline|raw
//     --prompt "texto"
//     --width 100
//     --timeout 180
//     --cancel-after-ms N   cancela o turno N ms após o 1º fragmento
//                           (cenário D do FIX_TUI: cancelamento)
//
// Cenários manuais do FIX_TUI (Etapa 6):
//   D — cancelamento:  --cancel-after-ms 1000
//   B — resposta longa: --prompt "conto extenso..." (as métricas de terços
//       mostram a degradação progressiva do render)
//   G — ferramentas:    --prompt "Use a ferramenta edit_file..." (o bench
//       aprova automaticamente e reporta requests/results)
//
// Saída: relatório em texto (parser simples linha a linha).

using System.Collections.Concurrent;
using System.Diagnostics;
using Contracts.Protocol;
using CorviCode.App;
using CorviCode.Tui.Services;
using CorviCode.Tui.State;
using CorviCode.Tui.Views;
using Core.Abstractions;
using Core.Engine;
using CorviCode.Configuration;
using CorviCode.DependencyInjection;
using Infrastructure.Llm;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Cst = Contracts.Constants.Constants;

namespace CorviCode.Tui.Bench;

public static class Program
{
    public static async Task<int> Main(string[] args)
    {
        var options = BenchOptions.Parse(args);
        if (options is null)
        {
            return 1;
        }

        // Sessões, log e workspace isolados do repositório real: o cenário G
        // (edit_file) escreve dentro do workspace do bench, nunca no repo.
        var isolation = Path.Combine(Path.GetTempPath(), "corvicode-tui-bench", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(isolation);
        Environment.SetEnvironmentVariable(Cst.Env.PiSessionDir, Path.Combine(isolation, "sessions"));
        Environment.SetEnvironmentVariable(Cst.Env.PiHostLog, Path.Combine(isolation, "host.log"));
        Environment.SetEnvironmentVariable(Cst.Env.PiWorkspace, Path.Combine(isolation, "workspace"));
        Directory.CreateDirectory(Path.Combine(isolation, "workspace"));

        try
        {
            return options.Mode switch
            {
                BenchMode.Raw => await RunRawAsync(options),
                BenchMode.SelfTest => RunSelfTest(),
                _ => await RunPipelineAsync(options)
            };
        }
        finally
        {
            try
            {
                Directory.Delete(isolation, recursive: true);
            }
            catch
            {
                // Limpeza best-effort.
            }
        }
    }

    // ------------------------------------------------------------- pipeline

    private static async Task<int> RunPipelineAsync(BenchOptions options)
    {
        using var timeout = new CancellationTokenSource(
            TimeSpan.FromSeconds(options.TimeoutSeconds));
        var cancellationToken = timeout.Token;

        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            ContentRootPath = AppContext.BaseDirectory
        });
        builder.Logging.ClearProviders();

        var configuration = HostConfigurationLoader.Load(builder.Configuration);

        // Mesma composição do TuiApplication.Run (sem o bootstrapper do Ollama:
        // o bench exige um servidor já no ar e não quer processo extra).
        var sink = new TuiEventSink();
        var store = new SessionStore();
        var stores = new Dictionary<string, SessionStore>(StringComparer.Ordinal)
        {
            [configuration.InitialSession.Id] = store
        };
        var metrics = new PipelineMetrics();
        var recorder = new RecordingSink(sink, metrics);

        builder.Services.AddSingleton(sink);
        builder.Services.AddSingleton<IEventSink>(recorder);
        builder.Services
            .AddPiHostCore(configuration)
            .AddOllamaIntegration(configuration)
            .AddAgentTools(configuration);
        builder.Services.AddSingleton<SessionOrchestratorRegistry>();
        builder.Services.AddSingleton<TurnService>();

        using var host = builder.Build();
        var turns = host.Services.GetRequiredService<TurnService>();

        var queue = new BlockingCollection<Action>();

        // Dispatcher fiel ao Application.Invoke da TUI: enfileira sem bloquear
        // o produtor (o loop da UI drena em iterações próprias).
        sink.Dispatcher = action =>
        {
            if (!queue.IsAddingCompleted)
            {
                queue.Add(action);
            }
        };

        var sessionId = configuration.InitialSession.Id;
        sink.BySession = _ => stores.TryGetValue(_, out var found) ? found : null;
        sink.ByCorrelation = _ => store;

        // Render da UI simulada: exatamente o custo dominante de RenderSession
        // (ChatFormatter.Format sobre TODO o histórico, como ChatView.Rebuild).
        store.StateChanged += state =>
        {
            var sw = Stopwatch.StartNew();
            var lines = ChatFormatter.Format(state.Messages, options.Width, string.Empty);
            sw.Stop();
            GC.KeepAlive(lines);
            metrics.OnRender(sw.Elapsed.TotalMilliseconds, state.Messages);
        };

        // Aprova ferramentas automaticamente: o bench não pode travar
        // aguardando decisão humana. O delay simula a latência humana real:
        // o coordenador registra a decisão pendente logo após publicar o
        // ToolRequest — um Decide síncrono (dentro do publish) perderia essa
        // corrida. Na TUI real a aprovação chega via UI, jamais nesta corrida.
        recorder.OnToolRequest = id =>
        {
            _ = Task.Run(async () =>
            {
                try
                {
                    await Task.Delay(250);
                    turns.Decide(id, true);
                }
                catch
                {
                    // Decisão pode chegar após o turno; irrelevante para a medição.
                }
            });
        };

        var correlationId = Guid.NewGuid().ToString("D");
        var initCorrelationId = Guid.NewGuid().ToString("D");

        // Consumidor da "thread de UI": drena a fila o mais rápido possível
        // (limite inferior do custo real — o loop real drena + redesenha a tela).
        var consumer = Task.Run(() =>
        {
            foreach (var action in queue.GetConsumingEnumerable(CancellationToken.None))
            {
                try
                {
                    var sw = Stopwatch.StartNew();
                    action();
                    sw.Stop();
                    metrics.OnAction(sw.Elapsed.TotalMilliseconds);
                }
                catch (Exception exception)
                {
                    metrics.OnActionError(exception);
                }
            }
        }, cancellationToken);

        // Token do turno (como o cts da TUI): o cancelamento do cenário D
        // cancela apenas o turno, não o host.
        using var turnCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

        // Cenário D (FIX_TUI): cancela o turno N ms após o 1º fragmento —
        // espelha o Esc/Ctrl+C da TUI (CancelAction + cancel do token).
        if (options.CancelScenario)
        {
            _ = Task.Run(async () =>
            {
                try
                {
                    await metrics.FirstDeltaAsync;
                    if (options.CancelAfterMs > 0)
                    {
                        await Task.Delay(options.CancelAfterMs);
                    }

                    // Pelo mesmo motivo do Submit: o CancelAction entra pela
                    // fila (serialização da "UI"), nunca da thread do pool.
                    if (!queue.IsAddingCompleted)
                    {
                        queue.Add(() => store.Dispatch(new CancelAction(correlationId)));
                    }

                    turnCts.Cancel();
                }
                catch (OperationCanceledException)
                {
                    // Turno concluído antes do cancelamento: nada a fazer.
                }
            });
        }

        // Espera o consumidor aplicar o Submit (serialização da "UI").
        static async Task<bool> WaitForAppliedAsync(Func<bool> condicao, int timeoutMs = 5000)
        {
            var deadline = Environment.TickCount64 + timeoutMs;
            while (!condicao() && Environment.TickCount64 < deadline)
            {
                await Task.Delay(10);
            }

            return condicao();
        }

        var sw0 = Stopwatch.StartNew();
        try
        {
            await turns.InitializeAsync(sessionId, initCorrelationId, cancellationToken);
            metrics.MarkInitialize();

            // O Submit entra pela MESMA fila do consumidor: na TUI real todo
            // Dispatch do store é serializado na thread de UI (sink via
            // Application.Invoke + handlers na UI). Despachar da main thread
            // em paralelo ao consumidor provoca lost update no SessionStore
            // (Reduce lê estado velho e sobrescreve o Submit — anomalia
            // intermitente observada nos cenários longos).
            queue.Add(() => store.Dispatch(new SubmitAction(
                correlationId, options.Prompt, DateTimeOffset.UtcNow.UtcTicks)));

            var submitApplied = await WaitForAppliedAsync(
                () => store.State.ActiveCorrelationId == correlationId);
            metrics.MarkSubmit(sw0.Elapsed.TotalMilliseconds);

            Console.WriteLine(
                $"[diag] submit aplicado: {submitApplied} " +
                $"(Busy={store.State.Busy} msgs={store.State.Messages.Count} " +
                $"renders={metrics.Renders})");

            await turns.RunTurnAsync(sessionId, options.Prompt, correlationId, turnCts.Token);
            metrics.MarkTurnCompleted(sw0.Elapsed.TotalMilliseconds);

            Console.WriteLine(
                $"[diag] pós-turno: Busy={store.State.Busy} msgs={store.State.Messages.Count} " +
                $"renders={metrics.Renders} ações={metrics.Actions} fragmentos={metrics.Fragments}");
        }
        catch (OperationCanceledException)
        {
            Console.WriteLine($"TIMEOUT após {options.TimeoutSeconds}s — medição parcial.");
        }
        catch (Exception exception)
        {
            Console.WriteLine($"FALHA no turno: {exception.GetType().Name}: {exception.Message}");
        }
        finally
        {
            queue.CompleteAdding();
            await consumer;
        }

        // Cenário D — validação pós-cancelamento: fila drenada, store ocioso,
        // bolha fechada com marcador [cancelado] e nenhuma atualização pendente.
        var cancelValidation = options.CancelScenario
            ? await ValidateCancellationAsync(store, metrics)
            : null;

        PrintPipelineReport(options, configuration, metrics, sw0.Elapsed.TotalMilliseconds,
            cancelValidation, store);

        // Exit code: 2 = turno não completou; 3 = validação do cenário D falhou.
        if (metrics.TurnCompletedMs is null)
        {
            return 2;
        }

        return cancelValidation?.Passed == false ? 3 : 0;
    }

    /// <summary>
    /// Valida o estado pós-cancelamento (cenário D): após o turno encerrar e a
    /// fila drenar, o store fica ocioso, a bolha fecha com [cancelado] e não
    /// surge nenhuma render residual.
    /// </summary>
    private static async Task<CancelValidation> ValidateCancellationAsync(
        SessionStore store,
        PipelineMetrics metrics)
    {
        await Task.Delay(300);
        var idle = store.State.ActiveCorrelationId is null;
        var rendersAtDrain = metrics.Renders;
        var last = store.Messages.Count > 0 ? store.Messages[^1] : null;
        var bubbleClosed = last is { Streaming: false };
        var hasMarker = last is not null &&
                        last.Text.Contains(Cst.TuiStatus.CancelledMarker, StringComparison.Ordinal);

        // Janela extra: nenhuma ação residual pode gerar render após o drena.
        await Task.Delay(300);
        var noPendingRenders = metrics.Renders == rendersAtDrain;

        return new CancelValidation(idle, bubbleClosed, hasMarker, noPendingRenders);
    }

    private sealed record CancelValidation(
        bool Idle,
        bool BubbleClosed,
        bool HasCancelledMarker,
        bool NoPendingRenders)
    {
        public bool Passed => Idle && BubbleClosed && HasCancelledMarker && NoPendingRenders;
    }

    // ------------------------------------------------------------------ raw

    private static async Task<int> RunRawAsync(BenchOptions options)
    {
        using var timeout = new CancellationTokenSource(
            TimeSpan.FromSeconds(options.TimeoutSeconds));

        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            ContentRootPath = AppContext.BaseDirectory
        });
        builder.Logging.ClearProviders();
        var configuration = HostConfigurationLoader.Load(builder.Configuration);

        builder.Services.AddSingleton(configuration.Ollama);
        builder.Services.AddSingleton(new HttpClient
        {
            BaseAddress = new Uri(configuration.Ollama.BaseUrl),
            Timeout = Timeout.InfiniteTimeSpan
        });
        builder.Services.AddSingleton<ILlmProvider, OllamaProvider>();

        using var host = builder.Build();
        var provider = host.Services.GetRequiredService<ILlmProvider>();

        var messages = new List<LlmMessage>
        {
            new(Cst.Roles.System, configuration.Agent.SystemPrompt),
            new(Cst.Roles.User, options.Prompt)
        };

        var sw = Stopwatch.StartNew();
        double? firstChunkMs = null;
        var chunks = 0;
        var chars = 0;
        try
        {
            await foreach (var chunk in provider.StreamAsync(
                               messages, [], configuration.Ollama.Model, timeout.Token))
            {
                if (chunk.Text.Length > 0)
                {
                    firstChunkMs ??= sw.Elapsed.TotalMilliseconds;
                    chunks++;
                    chars += chunk.Text.Length;
                }
            }
        }
        catch (OperationCanceledException)
        {
            Console.WriteLine($"TIMEOUT após {options.TimeoutSeconds}s — medição parcial.");
        }

        var totalMs = sw.Elapsed.TotalMilliseconds;
        Console.WriteLine("=== Tui.Bench — modo raw (teto de geração) ===");
        Console.WriteLine($"Modelo:              {configuration.Ollama.Model}");
        Console.WriteLine($"NumCtx:              {configuration.Ollama.NumCtx}");
        Console.WriteLine($"Prompt:              \"{options.Prompt}\"");
        Console.WriteLine($"TTFT (1º fragmento): {Fmt(firstChunkMs)}");
        Console.WriteLine($"Total da geração:    {Fmt(totalMs)}");
        Console.WriteLine($"Fragmentos:          {chunks} ({chars} chars)");
        Console.WriteLine($"Vazão:               {FmtRate(chunks, totalMs)} fragmentos/s");
        return 0;
    }

    // ------------------------------------------------------------- selftest

    /// <summary>
    /// Validação em nível de store (sem Ollama/UI): Submit + N deltas + Final
    /// devem produzir N+2 mudanças de estado e acumular o texto na bolha —
    /// isola reducer/store do pipeline de eventos (diagnóstico do cen. B).
    /// </summary>
    private static int RunSelfTest()
    {
        var store = new SessionStore();
        var stateChanges = 0;
        store.StateChanged += _ => stateChanges++;

        var cid = Guid.NewGuid().ToString("D");
        const int fragments = 50;

        store.Dispatch(new SubmitAction(cid, "prompt de teste", DateTimeOffset.UtcNow.UtcTicks));
        for (var i = 0; i < fragments; i++)
        {
            store.Dispatch(new StreamDeltaAction(cid, $"fragment{i} "));
        }

        store.Dispatch(new StreamFinalAction(cid, DateTimeOffset.UtcNow.UtcTicks));

        var last = store.Messages[^1];
        var expectedText = string.Concat(
            Enumerable.Range(0, fragments).Select(i => $"fragment{i} "));
        var textOk = last.Text == expectedText;
        var closedOk = !last.Streaming;
        var changesOk = stateChanges == fragments + 2;

        Console.WriteLine("=== Tui.Bench — selftest (store/reducer) ===");
        Console.WriteLine($"Mudanças de estado:  {stateChanges} (esperado {fragments + 2})");
        Console.WriteLine($"Texto acumulado:     {(textOk ? "OK" : $"FALHOU ({last.Text.Length} chars)")}");
        Console.WriteLine($"Bolha fechada:       {(closedOk ? "OK" : "FALHOU")}");
        var passed = textOk && closedOk && changesOk;
        Console.WriteLine($"RESULTADO:           {(passed ? "PASSOU" : "FALHOU")}");
        return passed ? 0 : 1;
    }

    // ------------------------------------------------------------- relatório

    private static void PrintPipelineReport(
        BenchOptions options,
        HostConfiguration configuration,
        PipelineMetrics metrics,
        double wallMs,
        CancelValidation? cancelValidation,
        SessionStore store)
    {
        Console.WriteLine("=== Tui.Bench — modo pipeline (comportamento atual da TUI) ===");
        Console.WriteLine($"Modelo:              {configuration.Ollama.Model}");
        Console.WriteLine($"NumCtx:              {configuration.Ollama.NumCtx}");
        Console.WriteLine($"Largura do chat:     {options.Width}");
        Console.WriteLine($"Cenário:             {DescribeScenario(options)}");
        Console.WriteLine($"Prompt:              \"{options.Prompt}\"");
        Console.WriteLine();
        Console.WriteLine("-- Geração (Core -> eventos) --");
        Console.WriteLine($"TTFT (1º fragmento): {Fmt(metrics.FirstDeltaMs)}");
        Console.WriteLine($"Total até Final:     {Fmt(metrics.FinalEventMs)}");
        Console.WriteLine($"Fragmentos:          {metrics.Fragments} ({metrics.Chars} chars)");
        Console.WriteLine($"Métricas de contexto:{metrics.ContextEvents} eventos");
        Console.WriteLine($"Ferramentas:         {metrics.ToolRequests} requests / " +
                          $"{metrics.ToolResults} results ({metrics.ToolResultsOk} ok)");
        if (metrics.ToolNames.Count > 0)
        {
            Console.WriteLine($"Tools:               {string.Join(", ", metrics.ToolNames.Distinct())}");
        }

        Console.WriteLine($"Erros:               {metrics.Errors}");
        Console.WriteLine();
        Console.WriteLine("-- Apresentação (eventos -> UI simulada) --");
        Console.WriteLine($"Ações enfileiradas:  {metrics.Actions} (falhas: {metrics.ActionErrors})");
        Console.WriteLine($"Renders totais:      {metrics.Renders}");
        Console.WriteLine($"1º render c/ texto:  {Fmt(metrics.FirstTextRenderMs)}");
        if (metrics.FirstDeltaMs is { } first && metrics.FirstTextRenderMs is { } firstText)
        {
            Console.WriteLine($"  (gap geração→UI:  {Fmt(firstText - first)})");
        }

        Console.WriteLine($"Tempo total render:  {Fmt(metrics.RenderTotalMs)}" +
                          $" (média {FmtRate(metrics.Renders, metrics.RenderTotalMs)} renders/s," +
                          $" máx {Fmt(metrics.RenderMaxMs)})");
        PrintRenderThirds(metrics);
        Console.WriteLine($"Tempo total ações:   {Fmt(metrics.ActionTotalMs)}");
        if (metrics.FinalEventMs is { } final && metrics.LastRenderMs is { } lastRender)
        {
            Console.WriteLine($"Último render:      {Fmt(lastRender)}" +
                              $" (atraso pós-Final: {Fmt(lastRender - final)})");
        }

        // Diagnóstico: o texto dos deltas realmente chegou ao store?
        var storeChars = store.Messages.Count > 0 ? store.Messages[^1].Text.Length : 0;
        Console.WriteLine($"Texto no store:      {storeChars} chars (fragmentos: {metrics.Chars})");

        if (cancelValidation is not null)
        {
            Console.WriteLine();
            Console.WriteLine("-- Validação cancelamento (cenário D) --");
            Console.WriteLine($"Store ocioso:         {(cancelValidation.Idle ? "OK" : "FALHOU")}");
            Console.WriteLine($"Bolha fechada:        {(cancelValidation.BubbleClosed ? "OK" : "FALHOU")}");
            Console.WriteLine($"Marcador [cancelado]: {(cancelValidation.HasCancelledMarker ? "OK" : "FALHOU")}");
            Console.WriteLine($"Sem renders pendentes:{(cancelValidation.NoPendingRenders ? " OK" : " FALHOU")}");
            Console.WriteLine($"RESULTADO:            {(cancelValidation.Passed ? "PASSOU" : "FALHOU")}");
        }

        Console.WriteLine();
        Console.WriteLine("-- Veredito --");
        Console.WriteLine($"Tempo de geração:    {Fmt(metrics.TurnCompletedMs)}");
        Console.WriteLine($"Tempo de apresentação:{Fmt(metrics.RenderTotalMs)}");
        if (metrics.RenderTotalMs is { } render && metrics.FinalEventMs is { } gen && gen > 0)
        {
            var ratio = render / gen;
            Console.WriteLine($"Ratio render/geração: {ratio:0.00}x" +
                              (ratio > 0.5
                                  ? "  <-- APRESENTAÇÃO É GARGALO (render concorre/atrasa o stream)"
                                  : "  <-- apresentação não domina o tempo de geração"));
        }

        Console.WriteLine($"Wall total:          {Fmt(wallMs)}");
    }

    private static string DescribeScenario(BenchOptions options)
    {
        if (options.CancelScenario)
        {
            return $"cancelamento {options.CancelAfterMs} ms após o 1º fragmento";
        }

        return options.Prompt == BenchOptions.DefaultPrompt ? "normal" : "personalizado";
    }

    /// <summary>
    /// Terços do turno (início/meio/fim): média de render por terço e nº de
    /// mensagens — evidencia (ou não) a degradação progressiva com o histórico
    /// (cenário B do FIX_TUI).
    /// </summary>
    private static void PrintRenderThirds(PipelineMetrics metrics)
    {
        var samples = metrics.RenderSamples;
        if (samples.Count < 9)
        {
            return;
        }

        var third = samples.Count / 3;
        PrintThird("início", samples.Take(third));
        PrintThird("meio", samples.Skip(third).Take(third));
        PrintThird("fim", samples.Skip(third * 2));
    }

    private static void PrintThird(string label, IEnumerable<(double Ms, int Messages)> samples)
    {
        var list = samples.ToList();
        if (list.Count == 0)
        {
            return;
        }

        var avgMs = list.Average(sample => sample.Ms);
        var avgMsgs = list.Average(sample => (double)sample.Messages);
        Console.WriteLine($"  Render terço {label,-6}: {avgMs,6:0.00} ms média" +
                          $" ({avgMsgs:0} msgs, n={list.Count})");
    }

    private static string Fmt(double? milliseconds) =>
        milliseconds is { } value
            ? value < 1000
                ? $"{value,8:0} ms"
                : $"{value / 1000.0,8:0.00} s"
            : "   n/d";

    private static string FmtRate(int count, double milliseconds) =>
        milliseconds > 0
            ? $"{count / (milliseconds / 1000.0):0.0}"
            : "0.0";

    // ------------------------------------------------------------- métricas

    private sealed class PipelineMetrics
    {
        private long _ticksAtStart;
        private readonly TaskCompletionSource _firstDelta =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly List<(double Ms, int Messages)> _renderSamples = [];

        public double? FirstDeltaMs { get; private set; }
        public double? FinalEventMs { get; private set; }
        public double? TurnCompletedMs { get; private set; }
        public double? FirstTextRenderMs { get; private set; }
        public double? LastRenderMs { get; private set; }
        public double RenderTotalMs { get; private set; }
        public double RenderMaxMs { get; private set; }
        public double ActionTotalMs { get; private set; }
        public int Fragments { get; private set; }
        public int Chars { get; private set; }
        public int ContextEvents { get; private set; }
        public int ToolRequests { get; private set; }
        public int ToolResults { get; private set; }
        public int ToolResultsOk { get; private set; }
        public int Errors { get; private set; }
        public int Actions { get; private set; }
        public int ActionErrors { get; private set; }
        public int Renders { get; private set; }

        /// <summary>Tools solicitadas no turno (cenário G).</summary>
        public List<string> ToolNames { get; } = [];

        /// <summary>Sinalizado no primeiro fragmento (gancho do cenário D).</summary>
        public Task FirstDeltaAsync => _firstDelta.Task;

        /// <summary>Amostras de render (ms + nº de mensagens) para os terços.</summary>
        public IReadOnlyList<(double Ms, int Messages)> RenderSamples => _renderSamples;

        public void MarkSubmit(double ms) => _ = ms;

        public void MarkInitialize() => _ticksAtStart = Stopwatch.GetTimestamp();

        public void MarkTurnCompleted(double wallMs) => TurnCompletedMs = wallMs;

        public void OnFirstDelta(double ms)
        {
            FirstDeltaMs ??= ms;
            _firstDelta.TrySetResult();
        }

        public void OnDelta(string text)
        {
            Fragments++;
            Chars += text.Length;
        }

        public void OnFinal(double ms) => FinalEventMs ??= ms;

        public void OnContextMetrics() => ContextEvents++;

        public void OnToolRequest(string name)
        {
            ToolRequests++;
            ToolNames.Add(name);
        }

        public void OnToolResult(bool ok)
        {
            ToolResults++;
            if (ok)
            {
                ToolResultsOk++;
            }
        }

        public void OnError() => Errors++;

        public void OnAction(double ms)
        {
            Actions++;
            ActionTotalMs += ms;
        }

        public void OnActionError(Exception exception)
        {
            ActionErrors++;
            Console.WriteLine($"[bench] falha ao processar ação: {exception.Message}");
        }

        public void OnRender(double ms, IReadOnlyList<ChatMessage> messages)
        {
            Renders++;
            RenderTotalMs += ms;
            RenderMaxMs = Math.Max(RenderMaxMs, ms);
            LastRenderMs = ElapsedMs();
            _renderSamples.Add((ms, messages.Count));

            if (FirstTextRenderMs is null &&
                messages is { Count: > 0 } &&
                messages[^1] is { Role: ChatRole.Assistant, Text.Length: > 0 })
            {
                FirstTextRenderMs = ElapsedMs();
            }
        }

        private double ElapsedMs() =>
            _ticksAtStart == 0
                ? 0d
                : (Stopwatch.GetTimestamp() - _ticksAtStart) * 1000.0 / Stopwatch.Frequency;
    }

    // ------------------------------------------------------------- recorder

    /// <summary>
    /// Decorator de IEventSink: carimba o tempo de cada evento do Core sem
    /// alterar o TuiEventSink (medição fora do caminho de produção).
    /// </summary>
    private sealed class RecordingSink(IEventSink inner, PipelineMetrics metrics)
        : IEventSink
    {
        private readonly Stopwatch _sw = Stopwatch.StartNew();

        /// <summary>Aprovação automática de ferramentas (atribuída após o build do host).</summary>
        public Action<string>? OnToolRequest { get; set; }

        public Task PublishAsync<T>(
            string type,
            T payload,
            string correlationId = "",
            CancellationToken cancellationToken = default)
        {
            var elapsed = _sw.Elapsed.TotalMilliseconds;
            switch (type)
            {
                case EventTypes.StreamDelta when payload is StreamDelta delta:
                    if (delta.Final)
                    {
                        metrics.OnFinal(elapsed);
                    }
                    else if (delta.Text.Length > 0)
                    {
                        metrics.OnFirstDelta(elapsed);
                        metrics.OnDelta(delta.Text);
                    }

                    break;

                case EventTypes.ContextMetrics:
                    metrics.OnContextMetrics();
                    break;

                case EventTypes.ToolRequest when payload is ToolRequest request:
                    metrics.OnToolRequest(request.Name);
                    OnToolRequest?.Invoke(request.ToolRequestId);
                    break;

                case EventTypes.ToolResult when payload is ToolResult result:
                    metrics.OnToolResult(result.Ok);
                    var detail = result.Text.Length > 200 ? result.Text[..200] : result.Text;
                    Console.WriteLine(
                        $"[bench] tool_result {result.Name} ok={result.Ok}: {detail}");
                    break;

                case EventTypes.ErrorEvent when payload is ErrorInfo error:
                    metrics.OnError();
                    Console.WriteLine($"[bench] error_event: {error.Code}: {error.Message}");
                    break;
            }

            return inner.PublishAsync(type, payload, correlationId, cancellationToken);
        }
    }

    // -------------------------------------------------------------- opções

    private enum BenchMode
    {
        Pipeline,
        Raw,
        SelfTest
    }

    private sealed record BenchOptions(
        BenchMode Mode,
        string Prompt,
        int Width,
        int TimeoutSeconds,
        int CancelAfterMs)
    {
        public const string DefaultPrompt =
            "Escreva um parágrafo curto e criativo sobre um robô que aprende a pintar quadros.";

        public bool CancelScenario => CancelAfterMs >= 0;

        public static BenchOptions? Parse(string[] args)
        {
            var mode = BenchMode.Pipeline;
            var prompt = DefaultPrompt;
            var width = 100;
            var timeout = 180;
            var cancelAfterMs = -1;

            for (var i = 0; i < args.Length; i++)
            {
                switch (args[i])
                {
                    case "--mode" when i + 1 < args.Length:
                        mode = args[++i].ToLowerInvariant() switch
                        {
                            "raw" => BenchMode.Raw,
                            "selftest" => BenchMode.SelfTest,
                            _ => BenchMode.Pipeline
                        };
                        break;

                    case "--prompt" when i + 1 < args.Length:
                        prompt = args[++i];
                        break;

                    case "--width" when i + 1 < args.Length &&
                                       int.TryParse(args[i + 1], out var parsedWidth):
                        width = Math.Clamp(parsedWidth, 20, 400);
                        i++;
                        break;

                    case "--timeout" when i + 1 < args.Length &&
                                          int.TryParse(args[i + 1], out var parsedTimeout):
                        timeout = Math.Clamp(parsedTimeout, 10, 3600);
                        i++;
                        break;

                    case "--cancel-after-ms" when i + 1 < args.Length &&
                                                  int.TryParse(args[i + 1], out var parsedCancel):
                        cancelAfterMs = Math.Clamp(parsedCancel, 0, 600_000);
                        i++;
                        break;

                    case "--help" or "-h":
                        PrintUsage();
                        return null;

                    default:
                        Console.WriteLine($"Opção desconhecida: {args[i]}");
                        PrintUsage();
                        return null;
                }
            }

            return new BenchOptions(mode, prompt, width, timeout, cancelAfterMs);
        }

        private static void PrintUsage() =>
            Console.WriteLine(
                "Uso: Tui.Bench [--mode pipeline|raw] [--prompt \"...\"] [--width N] " +
                "[--timeout seg] [--cancel-after-ms N]");
    }
}