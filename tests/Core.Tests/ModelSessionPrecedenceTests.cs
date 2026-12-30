// Precedência do modelo persistido na sessão sobre CORVICODE_MODEL/appsettings/fallback.
using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Contracts.Constants;
using Contracts.Models;
using Contracts.Protocol;
using Core.Abstractions;
using Core.Engine;
using Core.Policies;
using Xunit;

namespace Core.Tests;

public class ModelSessionPrecedenceTests
{
    private const string ConfiguredModel = "qwen3:4b";
    private const string PersistedModel = "llama3.2:3b";
    private const string SwitchedModel = "qwen3:8b";

    [Fact]
    public async Task ReabrirSessaoSalva_ModeloDaSessaoPrevaleceSobreConfiguracaoEPersisteTrocas()
    {
        var sessions = new MemorySessions();
        await sessions.SaveAsync(SessionSnapshot.Create(
            "s1", PersistedModel, Constants.Defaults.AgentName, "C:/temp", "main"));
        var sink = new RecordingSink();
        var registry = CreateRegistry(sessions, sink);

        var agent = await registry.GetAsync("s1");
        Assert.Equal(PersistedModel, agent.Model);

        await agent.SwitchModelAsync(SwitchedModel, "c1");

        Assert.Equal(SwitchedModel, (await sessions.GetAsync("s1"))!.Model);
        Assert.Equal(SwitchedModel, (await sessions.ListWithMetadataAsync()).Single().Model);
        var switched = sink.Events.Single(item => item.Type == EventTypes.ModelSwitched);
        using (var document = JsonDocument.Parse(switched.Payload))
        {
            Assert.Equal(SwitchedModel, document.RootElement.GetProperty("model").GetProperty("id").GetString());
            Assert.Equal(PersistedModel, document.RootElement.GetProperty("previousModel").GetProperty("id").GetString());
        }

        // Reabertura em um novo registry (nova execução do processo): o modelo
        // trocado via /model vence o modelo inicial da configuração/CORVICODE_MODEL.
        var reopened = CreateRegistry(sessions, new RecordingSink());
        Assert.Equal(SwitchedModel, (await reopened.GetAsync("s1")).Model);
    }

    [Fact]
    public async Task RunTurnAsync_QuandoPersistidoTemMaisMensagens_AdotaModeloPersistido()
    {
        var sessions = new MemorySessions();
        var provider = new TrackingProvider();
        var sink = new RecordingSink();
        var registry = CreateRegistry(sessions, sink, provider);

        var agent = await registry.GetAsync("s1");
        Assert.Equal(ConfiguredModel, agent.Model);

        var persisted = SessionSnapshot.Create(
            "s1", PersistedModel, Constants.Defaults.AgentName, "C:/temp", "main");
        persisted.Messages.Add(LegacySessionMessage.Create(Constants.Roles.User, "mensagem anterior"));
        await sessions.SaveAsync(persisted);

        await agent.RunTurnAsync("oi", "c2", "s1");

        Assert.Equal(PersistedModel, agent.Model);
        Assert.Equal(PersistedModel, provider.LastModel);
        Assert.Equal(PersistedModel, (await sessions.GetAsync("s1"))!.Model);
    }

    private static SessionOrchestratorRegistry CreateRegistry(
        ISessionRepository sessions,
        IEventSink sink,
        ILlmProvider? provider = null)
    {
        var settings = new AgentSettings("sistema", Constants.Defaults.NumCtx, 20);
        return new SessionOrchestratorRegistry(
            provider ?? new TrackingProvider(),
            new ContextBudgetManager(settings),
            new ToolExecutionCoordinator([], new AllowPolicy(), sink),
            sessions,
            sink,
            settings,
            SessionSnapshot.Create(
                "template", ConfiguredModel, Constants.Defaults.AgentName, "C:/temp", "main"));
    }

    private sealed class TrackingProvider : ILlmProvider
    {
        public string ModelName => ConfiguredModel;
        public string? LastModel { get; private set; }

        public Task<string> SendAsync(string prompt, CancellationToken cancellationToken = default) =>
            Task.FromResult("ok");

        public Task<string> SendAsync(string prompt, string? model, CancellationToken cancellationToken = default)
        {
            LastModel = model;
            return Task.FromResult("ok");
        }

        public IAsyncEnumerable<LlmChunk> StreamAsync(
            string prompt, CancellationToken cancellationToken = default) =>
            StreamAsync(prompt, null, cancellationToken);

        public async IAsyncEnumerable<LlmChunk> StreamAsync(
            string prompt,
            string? model,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            LastModel = model;
            await Task.CompletedTask;
            yield return new LlmChunk("ok", true, 1, 1);
        }

        public async IAsyncEnumerable<LlmResponseChunk> StreamAsync(
            IReadOnlyList<LlmMessage> messages,
            IReadOnlyList<LlmToolDefinition> tools,
            string? model,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            LastModel = model;
            await Task.CompletedTask;
            yield return new LlmResponseChunk("ok", true, [], 1, 1);
        }
    }

    private sealed class AllowPolicy : IPermissionPolicy
    {
        public PermissionDecision Decide(IAgentTool tool, string input) => PermissionDecision.Allow;
    }

    private sealed class RecordingSink : IEventSink
    {
        private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

        public List<(string Type, string Payload)> Events { get; } = [];

        public Task PublishAsync<T>(
            string type,
            T payload,
            string correlationId = "",
            CancellationToken cancellationToken = default)
        {
            Events.Add((type, JsonSerializer.Serialize(payload, Options)));
            return Task.CompletedTask;
        }
    }

    private sealed class MemorySessions : ISessionRepository
    {
        private readonly ConcurrentDictionary<string, SessionSnapshot> _items =
            new(StringComparer.OrdinalIgnoreCase);
        private readonly ConcurrentDictionary<string, SessionMetadata> _metadata =
            new(StringComparer.OrdinalIgnoreCase);

        public Task<SessionSnapshot?> GetAsync(string id, CancellationToken cancellationToken = default)
        {
            if (_items.TryGetValue(id, out var snapshot))
            {
                return Task.FromResult<SessionSnapshot?>(snapshot);
            }

            if (_metadata.TryGetValue(id, out var meta))
            {
                return Task.FromResult<SessionSnapshot?>(SessionSnapshot.Create(
                    meta.Id, meta.Model, meta.Agent, meta.Cwd, meta.Branch));
            }

            return Task.FromResult<SessionSnapshot?>(null);
        }

        public Task SaveAsync(SessionSnapshot snapshot, CancellationToken cancellationToken = default)
        {
            _items[snapshot.Id] = snapshot;
            return Task.CompletedTask;
        }

        public Task AppendAsync(
            string id,
            LegacySessionMessage message,
            SessionMetadata? metadata = null,
            CancellationToken cancellationToken = default)
        {
            var snapshot = _items.GetOrAdd(id, _ => SessionSnapshot.Create(
                id, ConfiguredModel, Constants.Defaults.AgentName, "C:/temp", "main"));
            snapshot.Messages.Add(message);
            if (metadata is not null) _metadata[id] = metadata;
            return Task.CompletedTask;
        }

        public Task UpdateMetadataAsync(SessionMetadata metadata, CancellationToken cancellationToken = default)
        {
            _metadata[metadata.Id] = metadata;
            if (_items.TryGetValue(metadata.Id, out var snapshot))
            {
                _items[metadata.Id] = snapshot with { Model = metadata.Model, UpdatedAt = metadata.UpdatedAt };
            }

            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<string>> ListAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<string>>([.. _items.Keys.OrderBy(key => key)]);

        public Task<IReadOnlyList<SessionMetadata>> ListWithMetadataAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<SessionMetadata>>([.. _metadata.Values.OrderBy(m => m.Id)]);

        public Task DeleteAsync(string id, CancellationToken cancellationToken = default)
        {
            _items.TryRemove(id, out _);
            _metadata.TryRemove(id, out _);
            return Task.CompletedTask;
        }
    }
}
