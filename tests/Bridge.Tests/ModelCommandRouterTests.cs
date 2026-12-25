// Comandos /model no roteador NDJSON: listagem do /api/tags e troca validada da sessão.
using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Contracts.Constants;
using Contracts.Models;
using Contracts.Protocol;
using Core.Abstractions;
using Core.Engine;
using Core.Policies;
using Harness.Bridge;
using Infrastructure.Llm;
using Infrastructure.Options;
using NSubstitute;
using Xunit;

namespace Bridge.Tests;

public class ModelCommandRouterTests
{
    private const string TagsBody = """
        {"models":[
          {"name":"qwen3:4b","size":2600000000,"details":{"quantization":"Q4_K_M","family":"qwen3"}},
          {"name":"llama3.2:3b","size":2000000000,"details":{"quantization":"Q8_0","family":"llama"}}
        ]}
        """;

    [Fact]
    public async Task ModelList_RetornaModelosDoOllamaComModeloAtivoMarcado()
    {
        var (router, sink, _) = Create(TagsBody);
        await DispatchListAsync(router, "c1");

        var result = sink.Events.Single(item => item.Type == EventTypes.ModelListResult);
        Assert.Equal("c1", result.CorrelationId);
        using var payload = JsonDocument.Parse(result.Payload);
        var root = payload.RootElement;
        Assert.True(root.GetProperty("ok").GetBoolean());
        var models = root.GetProperty("models");
        Assert.Equal(2, models.GetArrayLength());
        Assert.Equal("llama3.2:3b", models[0].GetProperty("name").GetString());
        Assert.False(models[0].GetProperty("active").GetBoolean());
        Assert.Equal("qwen3:4b", models[1].GetProperty("name").GetString());
        Assert.True(models[1].GetProperty("active").GetBoolean());
        Assert.Equal("Q4_K_M", models[1].GetProperty("quantization").GetString());
    }

    [Fact]
    public async Task ModelSwitch_ModeloInstalado_TrocaModeloDaSessaoEmRuntime()
    {
        var (router, sink, agents) = Create(TagsBody);
        await DispatchSwitchAsync(router, "s1", "llama3.2:3b", "c2");

        var switched = sink.Events.Single(item => item.Type == EventTypes.ModelSwitched);
        using (var payload = JsonDocument.Parse(switched.Payload))
        {
            Assert.Equal("llama3.2:3b", payload.RootElement.GetProperty("model").GetProperty("id").GetString());
            Assert.Equal("qwen3:4b", payload.RootElement.GetProperty("previousModel").GetProperty("id").GetString());
        }

        Assert.Equal("llama3.2:3b", (await agents.GetAsync("s1")).Model);
        await DispatchListAsync(router, "c3");
        var list = sink.Events.Single(item => item.Type == EventTypes.ModelListResult && item.CorrelationId == "c3");
        using (var payload = JsonDocument.Parse(list.Payload))
        {
            var models = payload.RootElement.GetProperty("models");
            Assert.True(models[0].GetProperty("active").GetBoolean());
            Assert.Equal("llama3.2:3b", models[0].GetProperty("name").GetString());
        }
    }

    [Fact]
    public async Task ModelSwitch_ModeloNaoInstalado_EmiteErroEMantemModeloAtivo()
    {
        var (router, sink, agents) = Create(TagsBody);
        await DispatchSwitchAsync(router, "s1", "nao-instalado:9b", "c4");

        Assert.DoesNotContain(sink.Events, item => item.Type == EventTypes.ModelSwitched);
        var error = sink.Events.Single(item => item.Type == EventTypes.ErrorEvent);
        using (var payload = JsonDocument.Parse(error.Payload))
        {
            Assert.Equal(ErrorCodes.ModelNotFound, payload.RootElement.GetProperty("code").GetString());
        }

        Assert.Equal("qwen3:4b", agents.TryGetActiveModel("s1") ?? (await agents.GetAsync("s1")).Model);
    }

    [Fact]
    public async Task ModelSwitch_OllamaOffline_EmiteErroEMantemModeloConfigurado()
    {
        var (router, sink, agents) = Create(TagsBody, new HttpRequestException("connection refused"));
        await DispatchSwitchAsync(router, "s1", "qwen3:4b", "c5");

        Assert.DoesNotContain(sink.Events, item => item.Type == EventTypes.ModelSwitched);
        var error = sink.Events.Single(item => item.Type == EventTypes.ErrorEvent);
        using (var payload = JsonDocument.Parse(error.Payload))
        {
            Assert.Equal(ErrorCodes.OllamaUnavailable, payload.RootElement.GetProperty("code").GetString());
        }

        Assert.Equal("qwen3:4b", agents.TryGetActiveModel("s1") ?? (await agents.GetAsync("s1")).Model);
    }

    private static async Task DispatchListAsync(CommandRouter router, string correlationId)
    {
        var envelope = ProtocolEnvelope.Create(
            CommandTypes.ModelList,
            new ModelListRequest(),
            correlationId);
        await router.DispatchAsync(envelope.ToJson(), CancellationToken.None);
    }

    private static async Task DispatchSwitchAsync(
        CommandRouter router,
        string sessionId,
        string model,
        string correlationId)
    {
        var envelope = ProtocolEnvelope.Create(
            CommandTypes.ModelSwitch,
            new ModelSwitchRequest(sessionId, new ModelRef(Constants.Providers.Ollama, model)),
            correlationId);
        await router.DispatchAsync(envelope.ToJson(), CancellationToken.None);
    }

    private static (CommandRouter Router, CaptureSink Sink, SessionOrchestratorRegistry Agents) Create(
        string body,
        Exception? failure = null)
    {
        var handler = new TagsHandler(body, failure);
        var settings = new OllamaSettings();
        var catalog = new OllamaModelCatalog(
            new HttpClient(handler) { BaseAddress = new Uri(settings.BaseUrl) },
            settings,
            NullLogger<OllamaModelCatalog>.Instance);

        var sink = new CaptureSink();
        var agentSettings = new AgentSettings("sistema", Constants.Defaults.NumCtx, 20);
        var tools = new ToolExecutionCoordinator([], Substitute.For<IPermissionPolicy>(), sink);
        var sessions = Substitute.For<ISessionRepository>();
        var template = SessionSnapshot.Create(
            "template",
            Constants.Defaults.Model,
            Constants.Defaults.AgentName,
            "C:/temp",
            Constants.Protocol.UnknownBranch);
        var agents = new SessionOrchestratorRegistry(
            Substitute.For<ILlmProvider>(),
            new ContextBudgetManager(agentSettings),
            tools,
            sessions,
            sink,
            agentSettings,
            template);
        var router = new CommandRouter(
            agents,
            tools,
            sessions,
            sink,
            NullLogger<CommandRouter>.Instance,
            catalog);

        return (router, sink, agents);
    }

    private sealed class CaptureSink : IEventSink
    {
        private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

        public List<(string Type, string Payload, string CorrelationId)> Events { get; } = [];

        public Task PublishAsync<T>(
            string type,
            T payload,
            string correlationId = "",
            CancellationToken cancellationToken = default)
        {
            Events.Add((type, JsonSerializer.Serialize(payload, Options), correlationId));
            return Task.CompletedTask;
        }
    }

    private sealed class TagsHandler(string body, Exception? failure = null) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal(Constants.Endpoints.Tags, request.RequestUri?.AbsolutePath);
            if (failure is not null) throw failure;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(body)
            });
        }
    }
}
