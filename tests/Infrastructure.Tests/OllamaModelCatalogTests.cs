// Catálogo de modelos do Ollama: GET /api/tags com timeout curto e falha benigna.
using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Contracts.Constants;
using Infrastructure.Llm;
using Infrastructure.Options;
using Xunit;

namespace Infrastructure.Tests;

public class OllamaModelCatalogTests
{
    [Fact]
    public async Task ListAsync_OllamaOnline_DevolveModelosDoTags()
    {
        var handler = new TagsHandler("""
            {"models":[{"name":"qwen3:4b","size":2600000000,"details":{"quantization":"Q4_K_M"}}]}
            """);
        var sut = Create(handler);

        var result = await sut.ListAsync(CancellationToken.None);

        Assert.True(result.Ok);
        Assert.Equal(Constants.Endpoints.Tags, handler.Path);
        Assert.Equal(HttpMethod.Get, handler.Method);
        var model = Assert.Single(result.Models);
        Assert.Equal("qwen3:4b", model.Name);
        Assert.Equal("Q4_K_M", model.Quantization);
    }

    [Fact]
    public async Task ListAsync_HttpErro_NaoLancaERetornaFalha()
    {
        var sut = Create(new TagsHandler("erro", HttpStatusCode.InternalServerError));

        var result = await sut.ListAsync(CancellationToken.None);

        Assert.False(result.Ok);
        Assert.Empty(result.Models);
        Assert.Contains("500", result.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ListAsync_OllamaOffline_NaoLancaERetornaFalha()
    {
        var sut = Create(new OfflineHandler());

        var result = await sut.ListAsync(CancellationToken.None);

        Assert.False(result.Ok);
        Assert.Empty(result.Models);
        Assert.False(string.IsNullOrWhiteSpace(result.Error));
    }

    [Fact]
    public async Task ListAsync_TimeoutCurto_NaoLancaERetornaFalha()
    {
        var settings = new OllamaSettings { TagsTimeoutSeconds = 1 };
        var handler = new DelayedHandler();
        var http = new HttpClient(handler) { BaseAddress = new Uri(settings.BaseUrl) };
        var sut = new OllamaModelCatalog(http, settings, NullLogger<OllamaModelCatalog>.Instance);

        var result = await sut.ListAsync(CancellationToken.None);

        Assert.False(result.Ok);
        Assert.Contains("Tempo limite", result.Error, StringComparison.Ordinal);
    }

    private static OllamaModelCatalog Create(HttpMessageHandler handler)
    {
        var settings = new OllamaSettings();
        var http = new HttpClient(handler) { BaseAddress = new Uri(settings.BaseUrl) };
        return new OllamaModelCatalog(http, settings, NullLogger<OllamaModelCatalog>.Instance);
    }

    private sealed class TagsHandler(string body, HttpStatusCode status = HttpStatusCode.OK)
        : HttpMessageHandler
    {
        public string? Path { get; private set; }
        public HttpMethod? Method { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Path = request.RequestUri?.AbsolutePath;
            Method = request.Method;
            return Task.FromResult(new HttpResponseMessage(status)
            {
                Content = new StringContent(body)
            });
        }
    }

    private sealed class OfflineHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            throw new HttpRequestException("connection refused");
    }

    private sealed class DelayedHandler : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            await Task.Delay(TimeSpan.FromSeconds(10), cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"models":[]}""")
            };
        }
    }
}
