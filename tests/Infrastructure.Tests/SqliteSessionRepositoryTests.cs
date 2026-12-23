// O adapter SQLite preserva integralmente o contrato do repositório JSON atual.
using NSubstitute;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using Contracts.Models;
using Core.Abstractions;
using Infrastructure.Persistence;
using Infrastructure.Options;
using Xunit;

namespace Infrastructure.Tests;

public class SqliteSessionRepositoryTests
{
    [Fact]
    public async Task Operations_DelegateToCurrentJsonRepository()
    {
        var jsonRepository = Substitute.For<ISessionRepository>();
        var sut = new SqliteSessionRepository(jsonRepository);
        var snapshot = SessionSnapshot.Create("s1", "modelo", "geral", "C:/temp", "main");
        var message = LegacySessionMessage.Create("user", "oi");
        var metadata = SessionMetadata.Create("s1", "modelo", "geral", "C:/temp", "main");
        using var cts = new CancellationTokenSource();
        var cancellationToken = cts.Token;

        jsonRepository.GetAsync(snapshot.Id, cancellationToken).Returns(snapshot);
        jsonRepository.ListAsync(cancellationToken).Returns([snapshot.Id]);
        jsonRepository.ListWithMetadataAsync(cancellationToken).Returns([metadata]);

        Assert.Same(snapshot, await sut.GetAsync(snapshot.Id, cancellationToken));
        await sut.SaveAsync(snapshot, cancellationToken);
        await sut.AppendAsync(snapshot.Id, message, metadata, cancellationToken);
        await sut.UpdateMetadataAsync(metadata, cancellationToken);
        Assert.Equal([snapshot.Id], await sut.ListAsync(cancellationToken));
        Assert.Equal([metadata], await sut.ListWithMetadataAsync(cancellationToken));
        await sut.DeleteAsync(snapshot.Id, cancellationToken);

        await jsonRepository.Received(1).GetAsync(snapshot.Id, cancellationToken);
        await jsonRepository.Received(1).SaveAsync(snapshot, cancellationToken);
        await jsonRepository.Received(1).AppendAsync(snapshot.Id, message, metadata, cancellationToken);
        await jsonRepository.Received(1).UpdateMetadataAsync(metadata, cancellationToken);
        await jsonRepository.Received(1).ListAsync(cancellationToken);
        await jsonRepository.Received(1).ListWithMetadataAsync(cancellationToken);
        await jsonRepository.Received(1).DeleteAsync(snapshot.Id, cancellationToken);
    }

    [Fact]
    public async Task MigrationRunner_CreatesVersionedDatabaseSchema()
    {
        var directory = Directory.CreateTempSubdirectory("pi-sqlite-").FullName;

        try
        {
            var settings = new SessionSettings { Directory = directory };
            var logger = Substitute.For<ILogger<MigrationRunner>>();
            var runner = new MigrationRunner(settings, logger);

            await runner.RunAsync();

            var dbPath = Path.Combine(directory, "sessions.db");
            await using var connection = new SqliteConnection($"Data Source={dbPath}");
            await connection.OpenAsync();

            Assert.Equal(3, await ScalarCountAsync(connection, "schema_migrations"));
            Assert.Equal(1, await ScalarCountAsync(connection, "sessions"));
            Assert.Equal(1, await ScalarCountAsync(connection, "session_events"));
            Assert.Equal(1, await ScalarCountAsync(connection, "session_messages"));
            Assert.Equal(1, await ScalarCountAsync(connection, "session_messages_fts"));
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            Directory.Delete(directory, recursive: true);
        }
    }

    private static async Task<int> ScalarCountAsync(SqliteConnection connection, string table)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = table switch
        {
            "schema_migrations" => "SELECT COUNT(*) FROM schema_migrations",
            "sessions" => "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'sessions'",
            "session_events" => "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'session_events'",
            "session_messages" => "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'session_messages'",
            "session_messages_fts" => "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'session_messages_fts'",
            _ => throw new ArgumentOutOfRangeException(nameof(table))
        };

        return Convert.ToInt32(await command.ExecuteScalarAsync());
    }
}



