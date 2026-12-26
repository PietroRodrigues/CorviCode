// Adaptador fino sobre ILlmProvider (Core.Abstractions): streaming com
// cancelamento por CancellationToken, sem conhecer a UI.
// Origem: contrato Core.Abstractions.ILlmProvider.StreamAsync.
// Finalidade: acoplar a TUI .NET diretamente ao Core, sem segundo processo.
using System.Runtime.CompilerServices;
using Core.Abstractions;

namespace CorviCode.Tui.Services;

public sealed class LlmTurnBridge(ILlmProvider provider) : ITurnBridge
{
    public string ModelName => provider.ModelName;

    public async IAsyncEnumerable<TurnChunk> StreamAsync(
        string prompt,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await foreach (var chunk in provider
                           .StreamAsync(prompt, cancellationToken)
                           .WithCancellation(cancellationToken))
        {
            yield return new TurnChunk(chunk.Text, chunk.Done);
        }
    }
}