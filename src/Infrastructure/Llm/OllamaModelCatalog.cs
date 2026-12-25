// Descoberta dos modelos instalados no Ollama via GET /api/tags, com timeout
// curto e falha benigna: ausência do serviço nunca derruba a sessão.
using Microsoft.Extensions.Logging;
using Contracts.Constants;
using Infrastructure.Options;

namespace Infrastructure.Llm;

public sealed class OllamaModelCatalog(
    HttpClient httpClient,
    OllamaSettings settings,
    ILogger<OllamaModelCatalog> logger)
{
    public async Task<OllamaTagsResult> ListAsync(CancellationToken cancellationToken = default)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(
            Math.Max(1, settings.TagsTimeoutSeconds)));

        try
        {
            using var response = await httpClient.GetAsync(
                Constants.Endpoints.Tags,
                HttpCompletionOption.ResponseContentRead,
                timeout.Token);

            if (!response.IsSuccessStatusCode)
            {
                return Fail(string.Format(
                    Constants.Messages.OllamaTagsStatusTemplate,
                    (int)response.StatusCode));
            }

            var body = await response.Content.ReadAsStringAsync(timeout.Token);
            var result = OllamaTagsParser.Parse(body);
            if (!result.Ok)
            {
                logger.LogWarning(
                    Constants.Messages.LogOllamaTagsFailure,
                    settings.BaseUrl,
                    result.Error);
            }

            return result;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Fail(Constants.Messages.OllamaTagsTimeout);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidOperationException)
        {
            logger.LogWarning(ex, Constants.Messages.LogOllamaTagsFailure, settings.BaseUrl, ex.Message);
            return new OllamaTagsResult(false, [], ex.Message);
        }
    }

    private OllamaTagsResult Fail(string error)
    {
        logger.LogWarning(Constants.Messages.LogOllamaTagsFailure, settings.BaseUrl, error);
        return new OllamaTagsResult(false, [], error);
    }
}
