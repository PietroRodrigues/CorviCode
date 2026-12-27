// Guardrail do parsing de argumentos da CLI: modos, modelos e erros de uso.
using CorviCode.Cli;
using Xunit;

namespace Host.Tests;

public class CliOptionsTests
{
    [Fact]
    public void SemArgumentos_ModoTui()
    {
        // D1: o padrão do corvi é a TUI; o REPL exige --mini.
        var options = CliOptions.Parse([]);

        Assert.Equal(CliMode.Tui, options.Mode);
        Assert.Null(options.Model);
        Assert.Null(options.UsageError);
    }

    [Fact]
    public void MiniFlag_ModoRepl()
    {
        var options = CliOptions.Parse(["--mini"]);

        Assert.Equal(CliMode.Repl, options.Mode);
    }

    [Fact]
    public void MiniComModelo_ReplComModelo()
    {
        var options = CliOptions.Parse(["--mini", "-m", "qwen2.5:3b"]);

        Assert.Equal(CliMode.Repl, options.Mode);
        Assert.Equal("qwen2.5:3b", options.Model);
    }

    [Fact]
    public void MiniComSettings_SettingsVence()
    {
        // One-shot vence o modificador --mini (não abre frente interativa).
        var options = CliOptions.Parse(["--mini", "-s"]);

        Assert.Equal(CliMode.Settings, options.Mode);
    }

    [Fact]
    public void MiniMaisHelp_HelpVence()
    {
        var options = CliOptions.Parse(["--mini", "-h"]);

        Assert.Equal(CliMode.Help, options.Mode);
    }

    [Theory]
    [InlineData("-h")]
    [InlineData("--help")]
    [InlineData("-?")]
    public void FlagsDeAjuda_ModoHelp(string flag)
    {
        var options = CliOptions.Parse([flag]);

        Assert.Equal(CliMode.Help, options.Mode);
    }

    [Theory]
    [InlineData("-s")]
    [InlineData("--settings")]
    public void FlagsDeSettings_ModoSettings(string flag)
    {
        var options = CliOptions.Parse([flag]);

        Assert.Equal(CliMode.Settings, options.Mode);
    }

    [Fact]
    public void Migrate_ModoMigrate()
    {
        var options = CliOptions.Parse(["--migrate"]);

        Assert.Equal(CliMode.Migrate, options.Mode);
    }

    [Theory]
    [InlineData("-m")]
    [InlineData("--model")]
    public void ModelComValor_ModoPadraoTuiComModelo(string flag)
    {
        var options = CliOptions.Parse([flag, "qwen2.5:3b"]);

        Assert.Equal(CliMode.Tui, options.Mode);
        Assert.Equal("qwen2.5:3b", options.Model);
        Assert.Null(options.UsageError);
    }

    [Theory]
    [InlineData("-m")]
    [InlineData("--model")]
    public void ModelList_ListaModelos(string flag)
    {
        var options = CliOptions.Parse([flag, "list"]);

        Assert.Equal(CliMode.ListModels, options.Mode);
        Assert.Null(options.Model);
    }

    [Fact]
    public void ModelList_CaseInsensitive()
    {
        var options = CliOptions.Parse(["-m", "LIST"]);

        Assert.Equal(CliMode.ListModels, options.Mode);
    }

    [Theory]
    [InlineData("-m")]
    [InlineData("--model")]
    public void ModelSemValor_ErroDeUso(string flag)
    {
        var options = CliOptions.Parse([flag]);

        Assert.Equal(CliMode.Error, options.Mode);
        Assert.NotNull(options.UsageError);
    }

    [Fact]
    public void FlagDesconhecida_ErroDeUso()
    {
        var options = CliOptions.Parse(["-x"]);

        Assert.Equal(CliMode.Error, options.Mode);
        Assert.Contains("-x", options.UsageError, StringComparison.Ordinal);
    }

    [Fact]
    public void ArgumentoPosicional_ErroDeUso()
    {
        // A v1 não aceita prompts inline: texto solto é erro de uso.
        var options = CliOptions.Parse(["pergunte algo"]);

        Assert.Equal(CliMode.Error, options.Mode);
        Assert.NotNull(options.UsageError);
    }

    [Fact]
    public void AcoesConflictantes_ErroDeUso()
    {
        var options = CliOptions.Parse(["-h", "-s"]);

        Assert.Equal(CliMode.Error, options.Mode);
        Assert.NotNull(options.UsageError);
    }

    [Fact]
    public void MesmaFlagRepetida_SemConflito()
    {
        var options = CliOptions.Parse(["-s", "-s"]);

        Assert.Equal(CliMode.Settings, options.Mode);
    }

    [Fact]
    public void ModelSozinho_MantemTuiPadrao()
    {
        var options = CliOptions.Parse(["-m", "llama3.2:3b"]);

        Assert.Equal(CliMode.Tui, options.Mode);
        Assert.Equal("llama3.2:3b", options.Model);
    }
}