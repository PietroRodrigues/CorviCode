// O encerramento do Ollama é opt-in e controlado por variável de ambiente.
using System.IO;
using Microsoft.Extensions.Configuration;
using CorviCode.Configuration;
using Xunit;

namespace Host.Tests;

public class HostConfigurationLoaderTests
{
    [Fact]
    public void LogPath_VariavelAbsoluta_RespeitadaECriada()
    {
        var alvo = Path.Combine(Path.GetTempPath(), "corvicode-test-log", "corvicode-host.log");
        if (Directory.Exists(Path.GetDirectoryName(alvo))) Directory.Delete(Path.GetDirectoryName(alvo)!, true);

        WithEnv("CORVICODE_HOST_LOG", alvo, () =>
        {
            var resultado = HostConfigurationLoader.Load(Configuration()).LogPath;

            Assert.Equal(Path.GetFullPath(alvo), Path.GetFullPath(resultado));
            Assert.True(Directory.Exists(Path.GetDirectoryName(alvo)!));
        });
    }

    [Fact]
    public void LogPath_VariavelRelativa_ResolvidaContraWorkingDirectory()
    {
        WithEnv("CORVICODE_HOST_LOG", "logs-teste\\corvicode-host.log", () =>
        {
            var resultado = HostConfigurationLoader.Load(Configuration()).LogPath;

            Assert.EndsWith("logs-teste\\corvicode-host.log", Path.GetFullPath(resultado));
            Assert.True(Directory.Exists(Path.Combine(Directory.GetCurrentDirectory(), "logs-teste")));
        });
    }

    [Fact]
    public void LogPath_SemVariavelDev_RetornaCaminhoNaRaizDoRepo()
    {
        WithEnv("CORVICODE_HOST_LOG", null, () =>
        {
            var resultado = HostConfigurationLoader.Load(Configuration()).LogPath;

            Assert.EndsWith(Path.Combine("artifacts", "debug", "corvicode-host.log"), Path.GetFullPath(resultado));
            Assert.True(Directory.Exists(Path.GetDirectoryName(resultado)!));
        });
    }

    [Fact]
    public void StopOnExit_SemVariavel_UsaPadraoDesligado()
    {
        WithEnv("OLLAMA_STOP_ON_EXIT", null, () =>
        {
            var configuration = Configuration(includeStopOnExit: false);

            Assert.False(HostConfigurationLoader.Load(configuration).Ollama.StopOnExit);
        });
    }

    [Theory]
    [InlineData("0", false)]
    [InlineData("false", false)]
    [InlineData("1", true)]
    [InlineData("true", true)]
    public void StopOnExit_ComVariavel_SobrescreveConfiguracao(string value, bool expected)
    {
        WithEnv("OLLAMA_STOP_ON_EXIT", value, () =>
        {
            var configuration = Configuration(includeStopOnExit: false);

            Assert.Equal(expected, HostConfigurationLoader.Load(configuration).Ollama.StopOnExit);
        });
    }

    [Theory]
    [InlineData("1", true)]
    [InlineData("0", false)]
    public void AllowShell_ContinuaRespeitandoVariavel(string value, bool expected)
    {
        WithEnv("CORVICODE_ALLOW_SHELL", value, () =>
        {
            var configuration = Configuration();

            Assert.Equal(expected, HostConfigurationLoader.Load(configuration).Tools.AllowShell);
        });
    }

    [Fact]
    public void VariaveisLegadasPi_FuncionamComoFallbackEPerdemParaPrefixoAtual()
    {
        var atual = Path.Combine(Path.GetTempPath(), "corvicode-test-log", "atual.log");
        var legado = Path.Combine(Path.GetTempPath(), "corvicode-test-log", "legado.log");

        WithEnvs([("CORVICODE_HOST_LOG", (string?)null), ("PI_HOST_LOG", legado)], () =>
        {
            Assert.Equal(Path.GetFullPath(legado), Path.GetFullPath(HostConfigurationLoader.Load(Configuration()).LogPath));
        });

        WithEnvs([("CORVICODE_HOST_LOG", atual), ("PI_HOST_LOG", legado)], () =>
        {
            Assert.Equal(Path.GetFullPath(atual), Path.GetFullPath(HostConfigurationLoader.Load(Configuration()).LogPath));
        });
    }

    private static IConfiguration Configuration(bool includeStopOnExit = true)
    {
        var values = new Dictionary<string, string?>
        {
            ["Ollama:BaseUrl"] = "http://127.0.0.1:11434",
            ["Agent:AgentName"] = "geral"
        };
        if (includeStopOnExit) values["Ollama:StopOnExit"] = "true";

        return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    }

    private static void WithEnv(string name, string? value, Action action) =>
        WithEnvs([(name, value)], action);

    private static void WithEnvs((string Name, string? Value)[] values, Action action)
    {
        var previous = values.Select(v => (v.Name, Value: Environment.GetEnvironmentVariable(v.Name))).ToArray();
        try
        {
            foreach (var (name, value) in values) Environment.SetEnvironmentVariable(name, value);
            action();
        }
        finally
        {
            foreach (var (name, value) in previous) Environment.SetEnvironmentVariable(name, value);
        }
    }
}



