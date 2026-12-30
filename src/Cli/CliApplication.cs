// Composição e despacho da CLI: monta o host in-process (mesmas extensões de
// DI do host) e executa o modo pedido pelas opções.
// Origem: pontos de entrada das frentes de interface do CorviCode.
// Finalidade: único lugar que conhece HostConfigurationLoader/DI; REPL e
// modos one-shot (-l, -s, --migrate, -h) compartilham a mesma composição.
using Contracts.Protocol;
using Core.Abstractions;
using Core.Engine;
using CorviCode.App;
using CorviCode.Configuration;
using CorviCode.DependencyInjection;
using Infrastructure.Llm;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Cst = Contracts.Constants.Constants;

namespace CorviCode.Cli;

public static class CliApplication
{
    public static int Run(CliOptions options)
    {
        switch (options.Mode)
        {
            case CliMode.Help:
                Console.WriteLine(CliFormatter.Help());
                return ExitCodes.Success;

            case CliMode.Error:
                Console.Error.WriteLine(CliFormatter.UsageError(
                    options.UsageError ?? Cst.Cli.UsageHint));
                return ExitCodes.UsageError;

            case CliMode.Settings:
                return RunSettings();

            case CliMode.Migrate:
                return RunMigrations();

            case CliMode.ListModels:
                return RunListModels();

            case CliMode.Repl:
            default:
                return RunRepl(options.Model ?? string.Empty);
        }
    }

    private static int RunSettings()
    {
        var configuration = LoadConfiguration();
        Console.WriteLine(CliFormatter.SettingsView(
            configuration.Workspace,
            configuration.Ollama.Model,
            configuration.Ollama.BaseUrl,
            configuration.Sessions.Directory,
            configuration.LogPath,
            configuration.Tools.AllowShell));
        return ExitCodes.Success;
    }

    private static int RunMigrations()
    {
        using var host = BuildHost(out var configuration);
        Console.WriteLine(CliFormatter.MigrationsRunning());
        try
        {
            host.Services.GetRequiredService<IMigrationRunner>()
                .RunAsync(CancellationToken.None)
                .GetAwaiter()
                .GetResult();
            Console.WriteLine(CliFormatter.MigrationsCompleted());
            return ExitCodes.Success;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(CliFormatter.MigrationsFailed(ex.Message));
            return ExitCodes.Failure;
        }
    }

    private static int RunListModels()
    {
        using var host = BuildHost(out _);
        var turns = host.Services.GetRequiredService<TurnService>();
        try
        {
            var result = turns.ListModelsAsync(null, CancellationToken.None)
                .GetAwaiter()
                .GetResult();

            if (!result.Ok)
            {
                Console.Error.WriteLine(CliFormatter.ModelListError(
                    result.Error ?? CliFormatter.ServerUnavailable()));
                return ExitCodes.Failure;
            }

            Console.WriteLine(CliFormatter.ModelList(result.Models));
            return ExitCodes.Success;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(CliFormatter.GenericFailure(ex.Message));
            return ExitCodes.Failure;
        }
    }

    private static int RunRepl(string initialModel)
    {
        // O sink é criado antes do host para que o REPL e o container DI
        // compartilhem a mesma instância (eventos + aprovação no console).
        // Com output redirecionado (pipe/log), a animação fica desligada.
        var sink = new CliEventSink(Console.Out)
        {
            AnimateThinking = !Console.IsOutputRedirected
        };
        using var host = BuildHost(out var configuration, sink);

        var turns = host.Services.GetRequiredService<TurnService>();

        // Aprovação de ferramentas: leitura de tecla no console; sem console
        // interativo (stdin redirecionado), negar é o padrão seguro.
        sink.ApprovalHandler = request => ReadApproval(request, turns);

        var bootstrapper = host.Services.GetRequiredService<OllamaBootstrapper>();
        AppDomain.CurrentDomain.ProcessExit += (_, _) => bootstrapper.StopOnExit();

        // O Ollama sobe em segundo plano; o REPL não espera pelo bootstrap.
        // Quando o provedor responde, o num_ctx real ajusta o orçamento.
        _ = Task.Run(async () =>
        {
            try
            {
                await bootstrapper.StartAsync(CancellationToken.None);
                var detected = await host.Services.GetRequiredService<ILlmProvider>()
                    .GetContextWindowAsync(CancellationToken.None);
                if (detected is { } contextWindow)
                {
                    host.Services.GetRequiredService<ContextBudgetManager>()
                        .SetModelContextLimit(
                            Math.Min(contextWindow, configuration.Ollama.NumCtx));
                }
            }
            catch
            {
                // Bootstrap é best-effort: o REPL segue com o limite configurado.
            }
        });

        var repl = new CliRepl(turns, sink, Console.In, Console.Out);
        repl.RunAsync(initialModel, configuration.Workspace, CancellationToken.None)
            .GetAwaiter()
            .GetResult();
        return ExitCodes.Success;
    }

    private static bool ReadApproval(ToolRequest request, TurnService turns)
    {
        if (Console.IsInputRedirected)
        {
            return false;
        }

        while (true)
        {
            var key = Console.ReadKey(intercept: true);
            switch (key.Key)
            {
                case ConsoleKey.Y:
                    turns.Decide(request.ToolRequestId, true);
                    return true;
                case ConsoleKey.N:
                case ConsoleKey.Escape:
                    turns.Decide(request.ToolRequestId, false);
                    return false;
                default:
                    continue;
            }
        }
    }

    private static IHost BuildHost(out HostConfiguration configuration, CliEventSink? sink = null)
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            ContentRootPath = AppContext.BaseDirectory
        });

        configuration = HostConfigurationLoader.Load(builder.Configuration);

        // Log apenas em arquivo: o console pertence à CLI.
        configuration.ConfigureLogging(builder.Logging);

        // A CLI é a única sink de eventos do processo: a instância do REPL é
        // registrada direto; os modos one-shot usam uma sink descartável.
        var eventSink = sink ?? new CliEventSink(TextWriter.Null);
        builder.Services.AddSingleton(eventSink);
        builder.Services.AddSingleton<IEventSink>(eventSink);

        builder.Services
            .AddPiHostCore(configuration)
            .AddOllamaIntegration(configuration)
            .AddAgentTools(configuration);

        // Registry de sessões e adaptador in-process da CLI.
        builder.Services.AddSingleton<SessionOrchestratorRegistry>();
        builder.Services.AddSingleton<TurnService>();

        return builder.Build();
    }

    private static HostConfiguration LoadConfiguration()
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            ContentRootPath = AppContext.BaseDirectory
        });

        var configuration = HostConfigurationLoader.Load(builder.Configuration);
        configuration.ConfigureLogging(builder.Logging);
        return configuration;
    }

    private static class ExitCodes
    {
        public const int Success = 0;
        public const int Failure = 1;
        public const int UsageError = 2;
    }
}