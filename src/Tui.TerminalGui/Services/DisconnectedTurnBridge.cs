// Ponte de substituição até a composição real (ILlmProvider/AgentOrchestrator)
// entrar no ponto de entrada. Responde com um aviso em vez de chamar o host.
// Origem: scaffold da migração OpenTUI -> Terminal.Gui v2.
// Finalidade: manter a TUI executável antes da composição de DI do host.
using System.Runtime.CompilerServices;
using Cst = Contracts.Constants.Constants;

namespace CorviCode.Tui.Services;

public sealed class DisconnectedTurnBridge : ITurnBridge
{
    public string ModelName => Cst.TuiText.DisconnectedModel;

    public async IAsyncEnumerable<TurnChunk> StreamAsync(
        string prompt,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await Task.Yield();
        cancellationToken.ThrowIfCancellationRequested();
        yield return new TurnChunk(
            Cst.TuiText.BackendNotComposed,
            Done: true);
    }
}