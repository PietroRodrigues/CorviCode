// Serviço fino entre a UI e o Core: turnos, ferramentas, sessões e modelos passam pelo
// mesmo SessionOrchestratorRegistry/ToolExecutionCoordinator do host.
// Origem: adaptador in-process UI->Core (substituiu o roteador NDJSON antigo, removido).
// Finalidade: API síncrona-assíncrona para a TUI; eventos chegam pelo TuiEventSink.
using Contracts.Models;
using Contracts.Protocol;
using Core.Abstractions;
using Core.Engine;
using Infrastructure.Llm;
using Cst = Contracts.Constants.Constants;

namespace CorviCode.Tui.Services;

public sealed class AgentTurnService(
    SessionOrchestratorRegistry agents,
    ToolExecutionCoordinator tools,
    ISessionRepository sessions,
    OllamaModelCatalog catalog)
{
    /// <summary>Modelo padrão da configuração (appsettings/PI_MODEL).</summary>
    public string DefaultModel => agents.DefaultModel;

    public async Task RunTurnAsync(
        string sessionId,
        string text,
        string correlationId,
        CancellationToken cancellationToken)
    {
        var agent = await agents.GetAsync(sessionId, cancellationToken);
        await agent.RunTurnAsync(text, correlationId, sessionId, cancellationToken);
    }

    public async Task InitializeAsync(
        string sessionId,
        string correlationId,
        CancellationToken cancellationToken)
    {
        var agent = await agents.GetAsync(sessionId, cancellationToken);
        await agent.InitializeAsync(cancellationToken, correlationId);
    }

    public async Task CancelAsync(string? sessionId, CancellationToken cancellationToken) =>
        await agents.InterruptAsync(
            sessionId,
            Cst.Protocol.UserCancelReason,
            cancellationToken);

    public async Task ClearAsync(
        string sessionId,
        string correlationId,
        CancellationToken cancellationToken)
    {
        var agent = await agents.GetAsync(sessionId, cancellationToken);
        await agent.ClearAsync(correlationId, cancellationToken);
    }

    public async Task SwitchModelAsync(
        string sessionId,
        string model,
        string correlationId,
        CancellationToken cancellationToken)
    {
        var agent = await agents.GetAsync(sessionId, cancellationToken);
        await agent.SwitchModelAsync(model, correlationId, cancellationToken);
    }

    /// <summary>Resposta Y/N do usuário a uma ferramenta aguardando decisão.</summary>
    public void Decide(string toolRequestId, bool approved) =>
        tools.Decide(toolRequestId, approved);

    public async Task DeleteSessionAsync(string sessionId, CancellationToken cancellationToken) =>
        await agents.DeleteAsync(sessionId, cancellationToken);

    public Task<IReadOnlyList<SessionMetadata>> ListSessionsAsync(
        CancellationToken cancellationToken) =>
        sessions.ListWithMetadataAsync(cancellationToken);

    /// <summary>Lista dinâmica via /api/tags do Ollama (sem catálogo hardcoded).</summary>
    public async Task<IReadOnlyList<ModelListEntry>> ListModelsAsync(
        string? sessionId,
        CancellationToken cancellationToken)
    {
        var result = await catalog.ListAsync(cancellationToken);
        if (!result.Ok)
        {
            return [];
        }

        var active = agents.TryGetActiveModel(sessionId) ?? agents.DefaultModel;
        return [
            .. result.Models.Select(model => new ModelListEntry(
                model.Name,
                model.SizeBytes,
                model.Quantization,
                model.Family,
                string.Equals(model.Name, active, StringComparison.Ordinal)))
        ];
    }
}