using CorviCode.Tui.State;
using CorviCode.Tui.Views;
using Xunit;
using Cst = Contracts.Constants.Constants;

namespace CorviCode.Tui.Tests;

public sealed class ChatFormatterTests
{
    [Fact]
    public void VazioExibeBoasVindas()
    {
        var lines = ChatFormatter.Format([], 80);
        Assert.Equal(2, lines.Count);
        Assert.Equal(Cst.TuiText.ChatEmptyTitle, lines[0].Text);
        Assert.Contains(Cst.TuiText.ChatEmptySubtitle, lines[1].Text);
    }

    [Fact]
    public void DiferenciaPapeisErrosFerramentasECancelamento()
    {
        IReadOnlyList<ChatMessage> messages =
        [
            new("u1", ChatRole.User, "olá"),
            new("a1", ChatRole.Assistant, "resposta", Streaming: true),
            new("s1", ChatRole.System, "erro: internal · falha"),
            new("t1", ChatRole.Tool, "arquivo.txt", Name: "read_file", Ok: true),
            new("t2", ChatRole.Tool, "negado", Name: "write_file", Ok: false),
            new("th1", ChatRole.Thought, "analisando")
        ];

        var lines = ChatFormatter.Format(messages, 80);
        Assert.Equal(ChatLineKind.User, lines[0].Kind);
        Assert.Equal(Cst.TuiText.UserBar, lines[0].Bar);
        Assert.Contains("olá", lines[0].Text);

        Assert.Equal(ChatLineKind.Assistant, lines[1].Kind);
        Assert.Contains(Cst.TuiText.StreamingSuffix, lines[1].Text);

        Assert.Equal(ChatLineKind.Error, lines[2].Kind);
        Assert.Equal(ChatLineKind.ToolOk, lines[3].Kind);
        Assert.Contains(Cst.TuiText.ToolMarkerOk, lines[3].Text);
        Assert.Equal(ChatLineKind.ToolError, lines[4].Kind);
        Assert.Contains(Cst.TuiText.ToolMarkerError, lines[4].Text);
        Assert.Equal(ChatLineKind.Thought, lines[5].Kind);

        var cancelled = ChatFormatter.Format(
            [new("a2", ChatRole.Assistant, $"parcial{Cst.TuiText.NewLine}{Cst.TuiText.NewLine}{Cst.TuiStatus.CancelledMarker}")],
            80);
        Assert.Contains(cancelled, line =>
            line.Kind == ChatLineKind.Cancelled && line.Text.Contains(Cst.TuiStatus.CancelledMarker));
    }

    [Fact]
    public void ResumoDeMetricasVemEmLinhaPropriaDiscreta()
    {
        var lines = ChatFormatter.Format(
            [new("a1", ChatRole.Assistant, "resposta", Metrics: "geral · qwen3:4b · 1.2s · 8.0 tok/s")],
            80);

        Assert.Equal(2, lines.Count);
        Assert.Equal(ChatLineKind.Assistant, lines[0].Kind);
        Assert.Equal(ChatLineKind.Info, lines[1].Kind);
        Assert.Contains("tok/s", lines[1].Text);
        Assert.Equal(Cst.TuiText.ThinBar, lines[1].Bar);
    }

    [Fact]
    public void PensamentoAntesDoPrimeiroTokenEQuebraDeLinha()
    {
        var streaming = new ChatMessage("a1", ChatRole.Assistant, string.Empty, Streaming: true);
        var thinking = ChatFormatter.Format([streaming], 40, "...");
        Assert.Contains(thinking, line => line.Text.Contains("pensando..."));

        var longText = new string('x', 30);
        var wrapped = ChatFormatter.Format(
            [new("a2", ChatRole.Assistant, longText)],
            20);
        Assert.True(wrapped.Count > 1);
        Assert.All(wrapped, line => Assert.True(line.Text.Length <= 18));
    }
}
