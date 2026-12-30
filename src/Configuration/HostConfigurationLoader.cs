// Faz o binding das seções, aplica variáveis de ambiente e resolve workspace/log.
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Contracts.Configuration;
using Contracts.Constants;
using Contracts.Models;
using Core.Engine;
using Core.Policies;
using CorviCode.SystemProcess;
using Infrastructure.Diagnostics;
using Infrastructure.Options;

namespace CorviCode.Configuration;

public static class HostConfigurationLoader
{
    public static HostConfiguration Load(IConfiguration configuration)
    {
        var ollama = configuration.GetSection(Constants.Configuration.OllamaSection).Get<OllamaSettings>()
                     ?? new OllamaSettings();
        var agent = configuration.GetSection(Constants.Configuration.AgentSection).Get<AgentRuntimeSettings>()
                    ?? new AgentRuntimeSettings();
        var tools = configuration.GetSection(Constants.Configuration.ToolsSection).Get<ToolSettings>()
                    ?? new ToolSettings();
        var sessions = configuration.GetSection(Constants.Configuration.SessionsSection).Get<SessionSettings>()
                       ?? new SessionSettings();

        ApplyEnvironment(ollama, agent, tools, sessions);

        // O orçamento local nunca pode exceder o num_ctx efetivo enviado ao Ollama,
        // evitando truncamento silencioso de contexto.
        agent.ContextWindowTokens = Math.Min(agent.ContextWindowTokens, ollama.NumCtx);

        var workspace = Path.GetFullPath(
            EnvVars.Get(Constants.Env.CorviCodeWorkspace, Constants.Env.PiWorkspace) ?? Directory.GetCurrentDirectory());
        var sandbox = new WorkspaceSandboxPolicy(workspace, tools.AllowedFolders, tools.AllowShell);

        var initialSession = SessionSnapshot.Create(
            Guid.NewGuid().ToString(Constants.Formats.GuidN),
            ollama.Model,
            agent.AgentName,
            workspace,
            GitBranchReader.Read(workspace),
            agent.ContextWindowTokens);

        return new HostConfiguration(
            ollama,
            agent,
            tools,
            sessions,
            workspace,
            sandbox,
            new AgentSettings(
                agent.SystemPrompt,
                agent.ContextWindowTokens,
                agent.MaxHistoryMessages),
            initialSession,
            ParseLevel(EnvVars.Get(Constants.Env.CorviCodeLogLevel, Constants.Env.PiLogLevel)),
            ResolveLogPath());
    }

    private static void ApplyEnvironment(
        OllamaSettings ollama,
        AgentRuntimeSettings agent,
        ToolSettings tools,
        SessionSettings sessions)
    {
        ollama.BaseUrl = Environment.GetEnvironmentVariable(Constants.Env.OllamaBaseUrl) ?? ollama.BaseUrl;
        ollama.Model = EnvVars.Get(Constants.Env.CorviCodeModel, Constants.Env.PiModel) ?? ollama.Model;
        if (int.TryParse(
                EnvVars.Get(Constants.Env.CorviCodeNumCtx, Constants.Env.PiNumCtx),
                out var numCtx) &&
            numCtx is >= Constants.Limits.MinimumModelContextTokens and <= Constants.Limits.MaximumModelContextTokens)
        {
            ollama.NumCtx = numCtx;
        }

        ollama.ExecutablePath =
            Environment.GetEnvironmentVariable(Constants.Env.OllamaExecutable) ?? ollama.ExecutablePath;
        ollama.AutoStart = ParseBool(
            Environment.GetEnvironmentVariable(Constants.Env.OllamaAutoStart),
            ollama.AutoStart);
        ollama.StopOnExit = ParseBool(
            Environment.GetEnvironmentVariable(Constants.Env.OllamaStopOnExit),
            ollama.StopOnExit);

        if (int.TryParse(
                EnvVars.Get(Constants.Env.CorviCodeContextWindowTokens, Constants.Env.PiContextWindowTokens),
                out var context))
        {
            agent.ContextWindowTokens = context;
        }

        sessions.Directory =
            EnvVars.Get(Constants.Env.CorviCodeSessionDir, Constants.Env.PiSessionDir) ?? sessions.Directory;

        tools.AllowShell = ParseBool(
            EnvVars.Get(Constants.Env.CorviCodeAllowShell, Constants.Env.PiAllowShell),
            tools.AllowShell);
    }

    private static bool ParseBool(string? value, bool fallback)
    {
        if (string.IsNullOrWhiteSpace(value)) return fallback;
        if (value is Constants.Protocol.TrueValue ||
            value.Equals(Constants.Protocol.TrueWord, StringComparison.OrdinalIgnoreCase)) return true;
        if (value is Constants.Protocol.FalseValue ||
            value.Equals(Constants.Protocol.FalseWord, StringComparison.OrdinalIgnoreCase)) return false;
        return fallback;
    }

    private static LogLevel? ParseLevel(string? value) =>
        Enum.TryParse<LogLevel>(value, ignoreCase: true, out var level) ? level : null;

    private static string ResolveLogPath()
    {
        var configured = EnvVars.Get(Constants.Env.CorviCodeHostLog, Constants.Env.PiHostLog) ??
                         Path.Combine(
                             DiagnosticsPaths.DebugDirectory(),
                             Constants.Paths.HostLogFileName);

        var full = Path.GetFullPath(configured);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        return full;
    }
}




