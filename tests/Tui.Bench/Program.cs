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
using Harness.Configuration;
using Harness.DependencyInjection;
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

        // Sessões e log isolados do repositório real.
        var isolation = Path.Combine(Path.GetTempPath(), "corvicode-tui-bench", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(isolation);
        Environment.SetEnvironmentVariable(Cst.Env.PiSessionDir, Path.Combine(isolation, "sessions"));
        Environment.SetEnvironmentVariable(Cst.Env.PiHostLog, Path.Combine(isolation, "host.log"));

        try
        {
            return options.Mode == BenchMode.Raw
                ? await RunRawAsync(options)
                : await RunPipelineAsync(options);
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
        // aguardando decisão humana.
        recorder.OnToolRequest = id =>
        {
            try
            {
                turns.Decide(id, true);
            }
            catch
            {
                // Decisão pode chegar após o turno; irrelevante para a medição.
            }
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

        var sw0 = Stopwatch.StartNew();
        try
        {
            await turns.InitializeAsync(sessionId, initCorrelationId, cancellationToken);
            metrics.MarkInitialize();

            store.Dispatch(new SubmitAction(
                correlationId, options.Prompt, DateTimeOffset.UtcNow.UtcTicks));
            metrics.MarkSubmit(sw0.Elapsed.TotalMilliseconds);

            await turns.RunTurnAsync(sessionId, options.Prompt, correlationId, cancellationToken);
            metrics.MarkTurnCompleted(sw0.Elapsed.TotalMilliseconds);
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

        PrintPipelineReport(options, configuration, metrics, sw0.Elapsed.TotalMilliseconds);
        return metrics.TurnCompletedMs is null ? 2 : 0;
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

    // ------------------------------------------------------------- relatório

    private static void PrintPipelineReport(
        BenchOptions options,
        HostConfiguration configuration,
        PipelineMetrics metrics,
        double wallMs)
    {
        Console.WriteLine("=== Tui.Bench — modo pipeline (comportamento atual da TUI) ===");
        Console.WriteLine($"Modelo:              {configuration.Ollama.Model}");
        Console.WriteLine($"NumCtx:              {configuration.Ollama.NumCtx}");
        Console.WriteLine($"Largura do chat:     {options.Width}");
        Console.WriteLine($"Prompt:              \"{options.Prompt}\"");
        Console.WriteLine();
        Console.WriteLine("-- Geração (Core -> eventos) --");
        Console.WriteLine($"TTFT (1º fragmento): {Fmt(metrics.FirstDeltaMs)}");
        Console.WriteLine($"Total até Final:     {Fmt(metrics.FinalEventMs)}");
        Console.WriteLine($"Fragmentos:          {metrics.Fragments} ({metrics.Chars} chars)");
        Console.WriteLine($"Métricas de contexto:{metrics.ContextEvents} eventos");
        Console.WriteLine($"Ferramentas:         {metrics.ToolRequests} requests / {metrics.ToolResults} results");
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
        Console.WriteLine($"Tempo total ações:   {Fmt(metrics.ActionTotalMs)}");
        if (metrics.FinalEventMs is { } final && metrics.LastRenderMs is { } lastRender)
        {
            Console.WriteLine($"Último render:      {Fmt(lastRender)}" +
                              $" (atraso pós-Final: {Fmt(lastRender - final)})");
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
        public int Errors { get; private set; }
        public int Actions { get; private set; }
        public int ActionErrors { get; private set; }
        public int Renders { get; private set; }

        public void MarkSubmit(double ms) => _ = ms;

        public void MarkInitialize() => _ticksAtStart = Stopwatch.GetTimestamp();

        public void MarkTurnCompleted(double wallMs) => TurnCompletedMs = wallMs;

        public void OnFirstDelta(double ms) => FirstDeltaMs ??= ms;

        public void OnDelta(string text)
        {
            Fragments++;
            Chars += text.Length;
        }

        public void OnFinal(double ms) => FinalEventMs ??= ms;

        public void OnContextMetrics() => ContextEvents++;

        public void OnToolRequest() => ToolRequests++;

        public void OnToolResult() => ToolResults++;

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
                    metrics.OnToolRequest();
                    OnToolRequest?.Invoke(request.ToolRequestId);
                    break;

                case EventTypes.ToolResult:
                    metrics.OnToolResult();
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
        Raw
    }

    private sealed record BenchOptions(BenchMode Mode, string Prompt, int Width, int TimeoutSeconds)
    {
        public const string DefaultPrompt =
            "Escreva um parágrafo curto e criativo sobre um robô que aprende a pintar quadros.";

        public static BenchOptions? Parse(string[] args)
        {
            var mode = BenchMode.Pipeline;
            var prompt = DefaultPrompt;
            var width = 100;
            var timeout = 180;

            for (var i = 0; i < args.Length; i++)
            {
                switch (args[i])
                {
                    case "--mode" when i + 1 < args.Length:
                        mode = args[++i].Equals("raw", StringComparison.OrdinalIgnoreCase)
                            ? BenchMode.Raw
                            : BenchMode.Pipeline;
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

                    case "--help" or "-h":
                        PrintUsage();
                        return null;

                    default:
                        Console.WriteLine($"Opção desconhecida: {args[i]}");
                        PrintUsage();
                        return null;
                }
            }

            return new BenchOptions(mode, prompt, width, timeout);
        }

        private static void PrintUsage() =>
            Console.WriteLine(
                "Uso: Tui.Bench [--mode pipeline|raw] [--prompt \"...\"] [--width N] [--timeout seg]");
    }
}