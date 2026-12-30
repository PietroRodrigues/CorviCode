// Registros do Composition Root agrupados por responsabilidade.
using Microsoft.Extensions.DependencyInjection;
using Contracts.Constants;
using Core.Abstractions;
using Core.Engine;
using Core.Policies;
using CorviCode.Configuration;
using Infrastructure.Llm;
using Infrastructure.Persistence;
using Infrastructure.Tools;

namespace CorviCode.DependencyInjection;

public static class HostServiceCollectionExtensions
{
    public static IServiceCollection AddPiHostCore(
        this IServiceCollection services,
        HostConfiguration configuration)
    {
        services.AddSingleton(configuration.Ollama);
        services.AddSingleton(configuration.Agent);
        services.AddSingleton(configuration.Tools);
        services.AddSingleton(configuration.Sessions);
        services.AddSingleton(configuration.Sandbox);
        services.AddSingleton<IPermissionPolicy>(configuration.Sandbox);
        services.AddSingleton(configuration.InitialSession);
        services.AddSingleton(configuration.AgentCore);
        services.AddSingleton<ContextBudgetManager>();
        services.AddSingleton<JsonSessionRepository>();
        services.AddSingleton<ISessionRepository>(provider =>
            new SqliteSessionRepository(provider.GetRequiredService<JsonSessionRepository>()));
        services.AddSingleton<IMigrationRunner, MigrationRunner>();
        return services;
    }

    public static IServiceCollection AddOllamaIntegration(
        this IServiceCollection services,
        HostConfiguration configuration)
    {
        // Um único HttpClient: mesma BaseAddress e timeout de ambos os clients antigos.
        services.AddSingleton(new HttpClient
        {
            BaseAddress = new Uri(configuration.Ollama.BaseUrl),
            Timeout = Timeout.InfiniteTimeSpan
        });

        services.AddSingleton<ILlmProvider, OllamaProvider>();
        services.AddSingleton<OllamaModelCatalog>();
        services.AddSingleton<IOllamaProcessLauncher, OllamaProcessLauncher>();
        services.AddSingleton<IOllamaProcessDiscovery, OllamaProcessDiscovery>();
        services.AddSingleton<OllamaBootstrapper>();
        return services;
    }

    public static IServiceCollection AddAgentTools(
        this IServiceCollection services,
        HostConfiguration configuration)
    {
        services.AddSingleton<IAgentTool, SearchCodeTool>();
        services.AddSingleton<IAgentTool, ListDirectoryTool>();
        services.AddSingleton<IAgentTool, ReadFileTool>();
        services.AddSingleton<IAgentTool, EditFileTool>();
        services.AddSingleton<IAgentTool, ExecuteShellTool>();

        var options = new ToolExecutionOptions(
            Constants.Timeouts.DecisionSeconds,
            Math.Max(Constants.Timeouts.MinimumSeconds, configuration.Tools.ShellTimeoutSeconds));
        services.AddSingleton(options);

        // O container preenche tools, política, eventos e sandbox automaticamente.
        services.AddSingleton(provider =>
            ActivatorUtilities.CreateInstance<ToolExecutionCoordinator>(provider, options));
        return services;
    }

}




