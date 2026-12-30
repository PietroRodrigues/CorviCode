// Configuração já resolvida do host: evita reler env/variáveis espalhadas pelo Program.
using Microsoft.Extensions.Logging;
using Contracts.Models;
using Core.Engine;
using Core.Policies;
using CorviCode.Logging;
using Infrastructure.Options;

namespace CorviCode.Configuration;

public sealed record HostConfiguration(
    OllamaSettings Ollama,
    AgentRuntimeSettings Agent,
    ToolSettings Tools,
    SessionSettings Sessions,
    string Workspace,
    WorkspaceSandboxPolicy Sandbox,
    AgentSettings AgentCore,
    SessionSnapshot InitialSession,
    LogLevel? MinimumLevel,
    string LogPath)
{
    public void ConfigureLogging(ILoggingBuilder logging)
    {
        if (MinimumLevel is { } level)
        {
            logging.SetMinimumLevel(level);
        }

        logging.ClearProviders();
        logging.AddProvider(new HostFileLoggerProvider(LogPath));
    }
}




