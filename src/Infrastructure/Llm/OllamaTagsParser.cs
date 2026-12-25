// Parser defensivo de GET /api/tags: nunca lança para a TUI, apenas devolve
// o resultado (ou o motivo da falha) para o catálogo de modelos.
using System.Text.Json;
using Contracts.Constants;

namespace Infrastructure.Llm;

public sealed record OllamaModelInfo(
    string Name,
    long? SizeBytes,
    string? Quantization,
    string? Family,
    string? ModifiedAt);

public sealed record OllamaTagsResult(
    bool Ok,
    IReadOnlyList<OllamaModelInfo> Models,
    string? Error = null);

public static class OllamaTagsParser
{
    public static OllamaTagsResult Parse(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;

            if (root.ValueKind != JsonValueKind.Object ||
                !root.TryGetProperty(Constants.Json.Models, out var array) ||
                array.ValueKind != JsonValueKind.Array)
            {
                return Fail(Constants.Messages.OllamaTagsInvalidJson);
            }

            var models = new List<OllamaModelInfo>();
            var seen = new HashSet<string>(StringComparer.Ordinal);

            foreach (var item in array.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object ||
                    !item.TryGetProperty(Constants.Json.Name, out var nameElement) ||
                    nameElement.ValueKind != JsonValueKind.String)
                {
                    continue;
                }

                var name = nameElement.GetString();
                if (string.IsNullOrWhiteSpace(name) || !seen.Add(CanonicalTagKey(name)))
                {
                    continue;
                }

                models.Add(new OllamaModelInfo(
                    name,
                    ReadLong(item, Constants.Json.Size),
                    ReadNestedString(item, Constants.Json.Details, Constants.Json.QuantizationLevel) ??
                    ReadNestedString(item, Constants.Json.Details, Constants.Json.Quantization),
                    ReadNestedString(item, Constants.Json.Details, Constants.Json.Family),
                    ReadString(item, Constants.Json.ModifiedAt)));
            }

            models.Sort((left, right) => string.CompareOrdinal(left.Name, right.Name));
            return new OllamaTagsResult(true, models);
        }
        catch (JsonException)
        {
            return Fail(Constants.Messages.OllamaTagsInvalidJson);
        }
    }

    private static OllamaTagsResult Fail(string error) => new(false, [], error);

    // O Ollama normaliza nomes sem tag para ":latest"; trata as duas formas como
    // a mesma entrada para não duplicar um modelo na lista do /model.
    private static string CanonicalTagKey(string name)
    {
        var normalized = name.Trim().TrimEnd(':');
        var slash = normalized.LastIndexOf('/');
        var colon = normalized.LastIndexOf(':');
        return colon > slash && colon < normalized.Length - 1
            ? normalized
            : normalized + ":latest";
    }

    private static string? ReadString(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static long? ReadLong(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.TryGetInt64(out var number)
            ? number
            : null;

    private static string? ReadNestedString(JsonElement element, string parent, string name) =>
        element.TryGetProperty(parent, out var nested) &&
        nested.ValueKind == JsonValueKind.Object
            ? ReadString(nested, name)
            : null;
}
