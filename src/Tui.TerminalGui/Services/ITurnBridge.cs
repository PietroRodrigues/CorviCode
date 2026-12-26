// Ponte fina entre a UI e o Core (AgentOrchestrator/contratos existentes).
// Origem: migração da TUI OpenTUI; o transporte NDJSON foi eliminado porque
// tudo agora roda no mesmo processo .NET.
// Finalidade: streaming de turnos com CancellationToken; sem lógica de UI aqui.
namespace CorviCode.Tui.Services;

public interface ITurnBridge
{
    string ModelName { get; }

    IAsyncEnumerable<TurnChunk> StreamAsync(string prompt, CancellationToken cancellationToken = default);
}

public readonly record struct TurnChunk(string Text, bool Done);