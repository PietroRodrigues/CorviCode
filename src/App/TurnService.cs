// Serviço fino compartilhado entre as frentes (Cli/Tui) e o Core: turnos,
// modelos e decisões de ferramenta passam pelo mesmo
// SessionOrchestratorRegistry/ToolExecutionCoordinator do host.
// Origem: extração D2 do CliTurnService (docs/BacklogTUI.md); superfície igual
// ao AgentTurnService da TUI de referência (a6574da).
// Finalidade: API assíncrona única UI->Core; eventos chegam pelos sinks de cada
// frente (CliEventSink no console; TuiEventSink no estado da TUI).
using Contracts.Models;
using Contracts.Protocol;
using Core.Abstractions;
using Core.Engine;
using Infrastructure.Llm;
using Cst = Contracts.Constants.Constants;

namespace CorviCode.App;

public sealed class TurnService(
    SessionOrchestratorRegistry agents,
    ToolExecutionCoordinator tools,
    OllamaModelCatalog catalog,
    ISessionRepository sessions)
{
    /// <summary>Modelo padrão da configuração (appsettings/CORVICODE_MODEL).</summary>
    public string DefaultModel => agents.DefaultModel;

    /// <summary>Modelo ativo da sessão; cai no padrão quando ainda não há orchestrator.</summary>
    public string ActiveModel(string sessionId) =>
        agents.TryGetActiveModel(sessionId) ?? agents.DefaultModel;

    public async Task RunTurnAsync(
        string sessionId,
        string text,
        string correlationId,
        CancellationToken cancellationToken)
    {
        var agent = await agents.GetAsync(sessionId, cancellationToken);
        await agent.RunTurnAsync(text, correlationId, sessionId, cancellationToken);
    }

    /// <summary>
    /// Inicializa a sessão (abertura/troca): publica ContextMetrics + snapshot —
    /// é o que leva o status de "conectando…" a "pronto" no boot da TUI.
    /// </summary>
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

    /// <summary>Exclui a sessão do host (fechar aba de sessão real — RF-11).</summary>
    public Task DeleteSessionAsync(string sessionId, CancellationToken cancellationToken) =>
        agents.DeleteAsync(sessionId, cancellationToken);

    /// <summary>Lista metadados das sessões persistidas (picker/restore — RF-11).</summary>
    public Task<IReadOnlyList<SessionMetadata>> ListSessionsAsync(
        CancellationToken cancellationToken) =>
        sessions.ListWithMetadataAsync(cancellationToken);

    /// <summary>
    /// Renomeia a sessão (BT-05c): atualiza o título nos metadados persistidos.
    /// </summary>
    public async Task RenameSessionAsync(
        string sessionId,
        string title,
        CancellationToken cancellationToken)
    {
        var all = await sessions.ListWithMetadataAsync(cancellationToken);
        var current = all.FirstOrDefault(metadata =>
            string.Equals(metadata.Id, sessionId, StringComparison.Ordinal));

        if (current is null)
        {
            throw new InvalidOperationException(string.Format(
                Cst.TuiText.SessionNotFoundForRenameTemplate, sessionId));
        }

        await sessions.UpdateMetadataAsync(
            current with
            {
                Title = title,
                UpdatedAt = DateTimeOffset.UtcNow.ToString(Cst.Formats.TimestampRoundtrip)
            },
            cancellationToken);
    }

    /// <summary>Lista dinâmica via /api/tags do servidor (sem catálogo hardcoded).</summary>
    public async Task<ModelListResultEvent> ListModelsAsync(
        string? sessionId,
        CancellationToken cancellationToken)
    {
        var result = await catalog.ListAsync(cancellationToken);
        if (!result.Ok)
        {
            return new ModelListResultEvent(false, [], result.Error);
        }

        var active = agents.TryGetActiveModel(sessionId) ?? agents.DefaultModel;
        return new ModelListResultEvent(
            true,
            [
                .. result.Models.Select(model => new ModelListEntry(
                    model.Name,
                    model.SizeBytes,
                    model.Quantization,
                    model.Family,
                    string.Equals(model.Name, active, StringComparison.Ordinal)))
            ],
            null);
    }
}