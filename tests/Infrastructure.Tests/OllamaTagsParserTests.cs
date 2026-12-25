// Parser defensivo de GET /api/tags: nomes, tamanho, quantização e família.
using Infrastructure.Llm;
using Xunit;

namespace Infrastructure.Tests;

public class OllamaTagsParserTests
{
    [Fact]
    public void Parse_ModelosValidos_ExtraiNomesEDetalhesOrdenados()
    {
        var body = """
            {
              "models": [
                {
                  "name": "qwen3:4b",
                  "size": 2600000000,
                  "details": { "quantization": "Q4_K_M", "family": "qwen3" },
                  "modified_at": "2026-01-01T00:00:00Z"
                },
                {
                  "name": "llama3.2:3b",
                  "size": 2000000000,
                  "details": { "quantization": "Q8_0", "family": "llama" }
                }
              ]
            }
            """;

        var result = OllamaTagsParser.Parse(body);

        Assert.True(result.Ok);
        Assert.Null(result.Error);
        Assert.Equal(2, result.Models.Count);
        Assert.Equal("llama3.2:3b", result.Models[0].Name);
        Assert.Equal(2_000_000_000, result.Models[0].SizeBytes);
        Assert.Equal("Q8_0", result.Models[0].Quantization);
        Assert.Equal("llama", result.Models[0].Family);
        Assert.Equal("qwen3:4b", result.Models[1].Name);
        Assert.Equal("Q4_K_M", result.Models[1].Quantization);
        Assert.Equal("qwen3", result.Models[1].Family);
        Assert.Equal("2026-01-01T00:00:00Z", result.Models[1].ModifiedAt);
    }

    [Fact]
    public void Parse_ItensInvalidosOuDuplicados_IgnoraSemLancar()
    {
        var body = """
            {
              "models": [
                { "name": "qwen3:4b" },
                { "name": "qwen3:4b" },
                { "name": "" },
                { "name": 42 },
                "nao-e-objeto",
                null
              ]
            }
            """;

        var result = OllamaTagsParser.Parse(body);

        Assert.True(result.Ok);
        var model = Assert.Single(result.Models);
        Assert.Equal("qwen3:4b", model.Name);
        Assert.Null(model.SizeBytes);
        Assert.Null(model.Quantization);
    }

    [Fact]
    public void Parse_ListaVazia_DevolveOkSemModelos()
    {
        var result = OllamaTagsParser.Parse("""{"models":[]}""");

        Assert.True(result.Ok);
        Assert.Empty(result.Models);
    }

    [Theory]
    [InlineData("nao e json")]
    [InlineData("{}")]
    [InlineData("""{"models":{}}""")]
    [InlineData("[]")]
    public void Parse_RespostaInvalida_DevolveErroSemLancar(string body)
    {
        var result = OllamaTagsParser.Parse(body);

        Assert.False(result.Ok);
        Assert.Empty(result.Models);
        Assert.False(string.IsNullOrWhiteSpace(result.Error));
    }

    [Fact]
    public void Parse_DetailsAusenteOuNulo_DevolveCamposOpcionaisSemLancar()
    {
        var body = """
            {
              "models": [
                { "name": "qwen3:4b", "size": 2497293931, "details": null },
                { "name": "llama3.2:3b", "details": {} },
                { "name": "phi4:14b", "details": { "quantization": null, "family": 42 } }
              ]
            }
            """;

        var result = OllamaTagsParser.Parse(body);

        Assert.True(result.Ok);
        Assert.Equal(3, result.Models.Count);
        Assert.All(result.Models, model =>
        {
            Assert.Null(model.Quantization);
            Assert.Null(model.Family);
        });
        Assert.Equal(2_497_293_931, result.Models[2].SizeBytes);
    }

    [Fact]
    public void Parse_TagsLatestEExplicita_NaoDuplicaENaoColapsaTagsDiferentes()
    {
        var body = """
            {
              "models": [
                { "name": "qwen3:latest" },
                { "name": "qwen3" },
                { "name": "qwen3:" },
                { "name": "qwen3:4b" },
                { "name": "C:/modelos/local" },
                { "name": "C:/modelos/local:latest" }
              ]
            }
            """;

        var result = OllamaTagsParser.Parse(body);

        Assert.True(result.Ok);
        Assert.Equal(3, result.Models.Count);
        Assert.Equal(["C:/modelos/local", "qwen3:4b", "qwen3:latest"],
            result.Models.Select(model => model.Name).ToArray());
    }

    [Fact]
    public void Parse_PayloadRealDoOllama_ExtraiQuantizationLevel()
    {
        var body = """
            {
              "models": [
                {
                  "name": "qwen3:4b",
                  "model": "qwen3:4b",
                  "modified_at": "2026-12-24T16:00:14.4104292-03:00",
                  "size": 2497293931,
                  "digest": "359d7dd4bcdab3d86b87d73ac27966f4dbb9f5efdfcc75d34a8764a09474fae7",
                  "details": {
                    "parent_model": "",
                    "format": "gguf",
                    "family": "qwen3",
                    "families": ["qwen3"],
                    "parameter_size": "4.0B",
                    "quantization_level": "Q4_K_M",
                    "context_length": 262144,
                    "embedding_length": 2560,
                    "runner": "ggml"
                  },
                  "capabilities": ["completion", "tools", "thinking"]
                }
              ]
            }
            """;

        var result = OllamaTagsParser.Parse(body);

        Assert.True(result.Ok);
        var model = Assert.Single(result.Models);
        Assert.Equal("qwen3:4b", model.Name);
        Assert.Equal(2_497_293_931, model.SizeBytes);
        Assert.Equal("Q4_K_M", model.Quantization);
        Assert.Equal("qwen3", model.Family);
        Assert.Equal("2026-12-24T16:00:14.4104292-03:00", model.ModifiedAt);
    }
}
