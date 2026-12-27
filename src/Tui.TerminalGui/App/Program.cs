// Ponto de entrada da TUI em Terminal.Gui v2.
// Origem: migração da TUI OpenTUI (src/Tui) para .NET puro, sem segundo processo.
// Finalidade: compor o host in-process (Core + Ollama + ferramentas) com as
// mesmas extensões de DI do PiRuntime e iniciar o loop de renderização da v2.
// Observação: não há transporte externo; o TuiEventSink entrega os eventos do
// orquestrador direto ao estado da UI.
using CorviCode.Tui.App;
using CorviCode.Tui.Services;
// AgentTurnService: adaptador UI->Core (turnos, sessões, modelos, decisões de ferramenta).
using Core.Abstractions;
using Core.Engine;
using Harness.Configuration;
using Harness.DependencyInjection;
using Infrastructure.Llm;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

EnvFileLoader.Load();

var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
{
    ContentRootPath = AppContext.BaseDirectory
});

var configuration = HostConfigurationLoader.Load(builder.Configuration);

// Log apenas em arquivo: a TUI é dona do console.
configuration.ConfigureLogging(builder.Logging);

// A TUI é a única sink de eventos do processo.
var sink = new TuiEventSink();
builder.Services.AddSingleton(sink);
builder.Services.AddSingleton<IEventSink>(sink);

builder.Services
    .AddPiHostCore(configuration)
    .AddOllamaIntegration(configuration)
    .AddAgentTools(configuration);

// Registry de sessões e ponte in-process da UI (o Core roda no mesmo processo).
builder.Services.AddSingleton<SessionOrchestratorRegistry>();
builder.Services.AddSingleton<AgentTurnService>();

using var host = builder.Build();

var bootstrapper = host.Services.GetRequiredService<OllamaBootstrapper>();
AppDomain.CurrentDomain.ProcessExit += (_, _) => bootstrapper.StopOnExit();

// O Ollama sobe em segundo plano; a UI não espera pelo bootstrap. Quando o
// provedor responde, o num_ctx real ajusta o orçamento de contexto.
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
        // Bootstrap é best-effort: a TUI segue com o limite configurado.
    }
});

// Ctrl+C é tratado pela própria TUI: cancela o turno em andamento, nunca o
// processo. O encerramento sai pelo menu (/sair) ou quando a UI é parada.
var application = new TerminalGuiApplication(
    host.Services.GetRequiredService<AgentTurnService>(),
    sink,
    configuration);

await application.RunAsync(CancellationToken.None);
return 0;