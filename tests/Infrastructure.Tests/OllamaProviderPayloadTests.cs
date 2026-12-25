// Payload enviado ao Ollama: modelo ativo/override, options.num_ctx e think=false.
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Contracts.Constants;
using Core.Abstractions;
using Infrastructure.Llm;
using Infrastructure.Options;
using Xunit;

namespace Infrastructure.Tests;

public class OllamaProviderPayloadTests
{
    [Fact]
    public async Task SendAsync_EnviaModeloPadraoNumCtxEThinkFalse()
    {
        var handler = new CaptureHandler("""{"response":"ok","done":true}""");
        var sut = Create(handler);

        var text = await sut.SendAsync("oi", CancellationToken.None);

        Assert.Equal("ok", text);
        Assert.Equal(Constants.Endpoints.Generate, handler.Path);
        Assert.Equal(Constants.Defaults.Model, handler.Payload!.Value.GetProperty("model").GetString());
        Assert.False(handler.Payload!.Value.GetProperty("think").GetBoolean());
        Assert.Equal(
            Constants.Defaults.NumCtx,
            handler.Payload!.Value.GetProperty("options").GetProperty("num_ctx").GetInt32());
    }

    [Fact]
    public async Task SendAsync_ComOverrideDeModelo_UsaModeloDaSessao()
    {
        var handler = new CaptureHandler("""{"response":"ok","done":true}""");
        var sut = Create(handler);

        await sut.SendAsync("oi", "qwen3:8b", CancellationToken.None);

        Assert.Equal("qwen3:8b", handler.Payload!.Value.GetProperty("model").GetString());
        Assert.False(handler.Payload!.Value.GetProperty("think").GetBoolean());
        Assert.Equal(
            Constants.Defaults.NumCtx,
            handler.Payload!.Value.GetProperty("options").GetProperty("num_ctx").GetInt32());
    }

    [Fact]
    public async Task StreamAsyncChat_ComOverrideDeModelo_EnviaModeloNumCtxEThinkFalse()
    {
        var handler = new CaptureHandler("""{"message":{"content":"oi"},"done":true}""");
        var sut = Create(handler);
        var messages = new[] { new LlmMessage("user", "oi") };

        var chunks = new List<LlmResponseChunk>();
        await foreach (var chunk in sut.StreamAsync(
                           messages,
                           [],
                           "llama3.2:3b",
                           CancellationToken.None))
        {
            chunks.Add(chunk);
        }

        Assert.Equal(Constants.Endpoints.Chat, handler.Path);
        Assert.Equal("llama3.2:3b", handler.Payload!.Value.GetProperty("model").GetString());
        Assert.False(handler.Payload!.Value.GetProperty("think").GetBoolean());
        Assert.Equal(
            Constants.Defaults.NumCtx,
            handler.Payload!.Value.GetProperty("options").GetProperty("num_ctx").GetInt32());
        Assert.Contains(chunks, chunk => chunk.Done);
    }

    private static OllamaProvider Create(HttpMessageHandler handler)
    {
        var settings = new OllamaSettings
        {
            NumCtx = Constants.Defaults.NumCtx
        };
        var http = new HttpClient(handler) { BaseAddress = new Uri(settings.BaseUrl) };
        return new OllamaProvider(http, settings, NullLogger<OllamaProvider>.Instance);
    }

    private sealed class CaptureHandler(string body) : HttpMessageHandler
    {
        public string? Path { get; private set; }
        public JsonElement? Payload { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Path = request.RequestUri?.AbsolutePath;
            var content = await request.Content!.ReadAsStringAsync(cancellationToken);
            using var document = JsonDocument.Parse(content);
            Payload = document.RootElement.Clone();

            return new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent(body)
            };
        }
    }
}
