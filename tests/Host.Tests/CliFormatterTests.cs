// Guardrail do render puro da CLI: formatação sem I/O.
using Contracts.Constants;
using Contracts.Protocol;
using CorviCode.Cli;
using Xunit;

namespace Host.Tests;

public class CliFormatterTests
{
    [Fact]
    public void Help_ContemUsoEComandos()
    {
        var help = CliFormatter.Help();

        Assert.Contains(Constants.Cli.AppName, help, StringComparison.Ordinal);
        Assert.Contains(Constants.Cli.SlashSair, help, StringComparison.Ordinal);
        Assert.Contains(Constants.Cli.SlashModel, help, StringComparison.Ordinal);
        Assert.Contains("-m list", help, StringComparison.Ordinal);
    }

    [Fact]
    public void UsageError_TituloMotivoEHint()
    {
        var text = CliFormatter.UsageError("motivo qualquer");

        Assert.StartsWith(Constants.Cli.UsageErrorTitle, text, StringComparison.Ordinal);
        Assert.Contains("motivo qualquer", text, StringComparison.Ordinal);
        Assert.EndsWith(Constants.Cli.UsageHint, text, StringComparison.Ordinal);
    }

    [Fact]
    public void AssistantLabel_RomuloComNomeEModelo()
    {
        var label = CliFormatter.AssistantLabel("qwen2.5:3b");

        Assert.Contains(Constants.Cli.AppName, label, StringComparison.Ordinal);
        Assert.Contains("qwen2.5:3b", label, StringComparison.Ordinal);
        Assert.EndsWith(": ", label, StringComparison.Ordinal);
    }

    [Fact]
    public void Banner_IncludeModeloEWorkspace()
    {
        var banner = CliFormatter.Banner("qwen3:4b", @"C:\repo");

        Assert.Contains("qwen3:4b", banner, StringComparison.Ordinal);
        Assert.Contains(@"C:\repo", banner, StringComparison.Ordinal);
    }

    [Fact]
    public void ModelList_Vazia_MensagemDeDownload()
    {
        var text = CliFormatter.ModelList([]);

        Assert.Equal(Constants.Cli.ModelListEmpty, text);
    }

    [Fact]
    public void ModelList_Renumera_eMarcaAtivo()
    {
        var models = new List<ModelListEntry>
        {
            new("alpha:1b", 2_000_000_000, "Q4_K_M", null, false),
            new("beta:3b", null, null, "llama3", true)
        };

        var text = CliFormatter.ModelList(models);
        var lines = text.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);

        // Título + 2 linhas numeradas.
        Assert.Equal(3, lines.Length);
        Assert.Contains("1.", lines[1], StringComparison.Ordinal);
        Assert.Contains("alpha:1b", lines[1], StringComparison.Ordinal);
        Assert.Contains("2", lines[1], StringComparison.Ordinal);
        Assert.Contains("GB", lines[1], StringComparison.Ordinal);
        Assert.Contains("Q4_K_M", lines[1], StringComparison.Ordinal);
        Assert.Contains("2.", lines[2], StringComparison.Ordinal);
        Assert.Contains("beta:3b", lines[2], StringComparison.Ordinal);
        Assert.Contains(Constants.Cli.ModelActiveSuffix, lines[2], StringComparison.Ordinal);
        Assert.DoesNotContain("GB", lines[2], StringComparison.Ordinal);
    }

    [Fact]
    public void ModelListError_IncludeMotivo()
    {
        var text = CliFormatter.ModelListError("offline");

        Assert.Contains("offline", text, StringComparison.Ordinal);
    }

    [Fact]
    public void SettingsView_RumaTodosRotulos()
    {
        var text = CliFormatter.SettingsView("ws", "mod", "srv", "ses", "log", allowShell: true);

        Assert.Contains(Constants.Cli.SettingsWorkspace, text, StringComparison.Ordinal);
        Assert.Contains("ws", text, StringComparison.Ordinal);
        Assert.Contains(Constants.Cli.SettingsShellOn, text, StringComparison.Ordinal);

        var off = CliFormatter.SettingsView("ws", "mod", "srv", "ses", "log", allowShell: false);
        Assert.Contains(Constants.Cli.SettingsShellOff, off, StringComparison.Ordinal);
    }

    [Fact]
    public void ToolResultLine_MarcadoresOkFalha()
    {
        Assert.StartsWith(Constants.Cli.ToolOkMarker, CliFormatter.ToolResultLine(
            new ToolResult("id", "read_file", true, "ok")), StringComparison.Ordinal);

        Assert.StartsWith(Constants.Cli.ToolFailMarker, CliFormatter.ToolResultLine(
            new ToolResult("id", "edit_file", false, "erro")), StringComparison.Ordinal);
    }

    [Fact]
    public void ApprovalPrompt_TraduzRisco_ETruncaEntrada()
    {
        var longInput = new string('x', Constants.Cli.ApprovalInputChars + 50);
        var request = new ToolRequest("id", "edit_file", longInput, Constants.Cli.RiskWriteName, true);

        var prompt = CliFormatter.ApprovalPrompt(request);

        Assert.Contains("edit_file", prompt, StringComparison.Ordinal);
        Assert.Contains(Constants.Cli.RiskWrite, prompt, StringComparison.Ordinal);
        Assert.DoesNotContain(longInput, prompt, StringComparison.Ordinal);
        Assert.Contains(Constants.Cli.TruncationSuffix, prompt, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(Constants.Cli.RiskReadOnlyName, Constants.Cli.RiskReadOnly)]
    [InlineData(Constants.Cli.RiskWriteName, Constants.Cli.RiskWrite)]
    [InlineData(Constants.Cli.RiskShellName, Constants.Cli.RiskShell)]
    [InlineData("Outro", Constants.Cli.RiskUnknown)]
    public void ApprovalPrompt_RiscoConhecidoETraduzido(string risk, string expected)
    {
        var prompt = CliFormatter.ApprovalPrompt(
            new ToolRequest("id", "tool", "{}", risk, true));

        Assert.Contains(expected, prompt, StringComparison.Ordinal);
    }

    [Fact]
    public void ErrorLine_IncludeCodeEMessage()
    {
        var text = CliFormatter.ErrorLine("llm_failure", "falhou");

        Assert.Contains("llm_failure", text, StringComparison.Ordinal);
        Assert.Contains("falhou", text, StringComparison.Ordinal);
    }

    [Fact]
    public void SlashComandos_CasamComConstantes()
    {
        // O REPL compara com estas constantes; garantir que existem e são únicos.
        var commands = new[]
        {
            Constants.Cli.SlashSair,
            Constants.Cli.SlashExit,
            Constants.Cli.SlashHelp,
            Constants.Cli.SlashModel,
            Constants.Cli.SlashClear
        };

        Assert.Equal(commands.Length, commands.Distinct(StringComparer.Ordinal).Count());
        Assert.All(commands, command => Assert.StartsWith("/", command, StringComparison.Ordinal));
    }
}