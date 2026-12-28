// BT-05c (RF-11): TurnService.RenameSessionAsync atualiza o título nos
// metadados persistidos via UpdateMetadataAsync. Teste focado: o método só
// toca em ISessionRepository, então as demais dependências do TurnService
// podem ser nulas (nunca exercidas aqui).
using CorviCode.App;
using Contracts.Models;
using Core.Abstractions;
using Xunit;

namespace Host.Tests;

public class TurnServiceRenameTests
{
    private static TurnService BuildTurnService(FakeSessionRepository repository) =>
        new(null!, null!, null!, repository);

    [Fact]
    public async Task RenameSessionAsync_AtualizaTituloEUpdatedAt()
    {
        var repository = new FakeSessionRepository();
        repository.Metadata.Add(new SessionMetadata(
            "s1", "modelo", "agente", "/cwd", "main",
            "2026-01-01T00:00:00Z", "2026-01-01T00:00:00Z"));
        var turns = BuildTurnService(repository);

        await turns.RenameSessionAsync("s1", "novo titulo", CancellationToken.None);

        Assert.NotNull(repository.Updated);
        Assert.Equal("novo titulo", repository.Updated!.Title);
        Assert.NotEqual("2026-01-01T00:00:00Z", repository.Updated.UpdatedAt);
        Assert.Equal("novo titulo", repository.Metadata[0].Title);
    }

    [Fact]
    public async Task RenameSessionAsync_SessaoInexistente_Lanca()
    {
        var turns = BuildTurnService(new FakeSessionRepository());

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => turns.RenameSessionAsync("nao-existe", "x", CancellationToken.None));
    }

    private sealed class FakeSessionRepository : ISessionRepository
    {
        public List<SessionMetadata> Metadata { get; } = [];

        public SessionMetadata? Updated { get; private set; }

        public Task<SessionSnapshot?> GetAsync(
            string id,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<SessionSnapshot?>(null);

        public Task SaveAsync(
            SessionSnapshot snapshot,
            CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task AppendAsync(
            string id,
            LegacySessionMessage message,
            SessionMetadata? metadata = null,
            CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task UpdateMetadataAsync(
            SessionMetadata metadata,
            CancellationToken cancellationToken = default)
        {
            Updated = metadata;
            var index = Metadata.FindIndex(item =>
                string.Equals(item.Id, metadata.Id, StringComparison.Ordinal));
            if (index >= 0)
            {
                Metadata[index] = metadata;
            }

            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<string>> ListAsync(
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<string>>(
                [.. Metadata.Select(item => item.Id)]);

        public Task<IReadOnlyList<SessionMetadata>> ListWithMetadataAsync(
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<SessionMetadata>>(Metadata);

        public Task DeleteAsync(string id, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
    }
}