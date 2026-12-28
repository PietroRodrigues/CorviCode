// RF-05: ChatView — formatação via ChatFormatter, seleção por mouse (ciclo
// press/move/release persistente), scroll, jump-to-latest e cópia.
// A lógica de mouse é exercitada pelos métodos TryHandle* puros (sem driver);
// o smoke de desenho usa o FakeDriver.
using CorviCode.Tui;
using CorviCode.Tui.State;
using CorviCode.Tui.Views;
using Terminal.Gui.Input;
using Xunit;

namespace Host.Tests;

public class ChatViewTests
{
    private static IReadOnlyList<ChatMessage> Conversa() =>
    [
        new("u1", ChatRole.User, "olá"),
        new("a1", ChatRole.Assistant, "resposta completa aqui", Streaming: false)
    ];

    [Fact]
    public void Selecao_PressMoveRelease_PersisteAteCopiar()
    {
        var view = new ChatView();
        view.SetMessages(Conversa());

        // SetMessages cai no fim (sticky-bottom); sobe tudo para tornar as
        // linhas absolutas determinísticas (viewY 0/1 == linhas 0/1).
        view.ScrollUp(int.MaxValue);

        // Press inicia o arrasto (não seleciona ainda).
        Assert.True(view.TryHandleSelectionMouse(0, MouseFlags.LeftButtonPressed));
        Assert.False(view.HasSelection);

        // Movimento estende (flag neutra durante o grab).
        Assert.True(view.TryHandleSelectionMouse(1, MouseFlags.WheeledUp));
        Assert.True(view.HasSelection);
        Assert.Equal(0, view.SelectionStart);
        Assert.Equal(1, view.SelectionEnd);

        // Release finaliza MAS mantém a seleção (regressão do Ctrl+C).
        Assert.True(view.TryHandleSelectionMouse(1, MouseFlags.LeftButtonReleased));
        Assert.True(view.HasSelection);
        Assert.False(string.IsNullOrEmpty(view.SelectedText));

        // ClearSelection limpa sem apagar texto.
        view.ClearSelection();
        Assert.False(view.HasSelection);
        Assert.Equal(-1, view.SelectionStart);
    }

    [Fact]
    public void Selecao_ReleaseSemPress_NaoFazNada()
    {
        var view = new ChatView();
        view.SetMessages(Conversa());

        Assert.False(view.TryHandleSelectionMouse(0, MouseFlags.LeftButtonReleased));
    }

    [Fact]
    public void SelectAll_CobreTodoHistorico()
    {
        var view = new ChatView();
        view.SetMessages(Conversa());

        Assert.True(view.SelectAll());
        Assert.True(view.SelectionLength >= 1);
        Assert.Contains("olá", view.SelectedText, StringComparison.Ordinal);
    }

    [Fact]
    public void CopyableText_TranscricaoCompletaSemBarras()
    {
        var view = new ChatView();
        view.SetMessages(Conversa());

        var text = view.CopyableText();

        Assert.Contains("olá", text, StringComparison.Ordinal);
        Assert.Contains("resposta completa aqui", text, StringComparison.Ordinal);
        Assert.DoesNotContain("▎", text, StringComparison.Ordinal);
        Assert.DoesNotContain("▏", text, StringComparison.Ordinal);
    }

    [Fact]
    public void ScrollUp_JumpLatest_VoltaEFechaIndicador()
    {
        var view = new ChatView();
        var messages = new List<ChatMessage>();
        for (var i = 0; i < 20; i++)
        {
            messages.Add(new ChatMessage($"m{i}", ChatRole.User, $"linha {i} " + new string('x', 60)));
        }

        view.SetMessages(messages, forceScroll: true);
        view.ScrollUp(3);
        Assert.True(view.VisibleTop > 0);

        var jumped = false;
        view.JumpToLatestClicked += (_, _) => jumped = true;

        Assert.True(view.TryHandleJumpLatestClick(y: 0, MouseFlags.LeftButtonClicked));
        Assert.True(jumped);

        // Fora da linha 0 (posição do indicador), o clique não é consumido.
        Assert.False(view.TryHandleJumpLatestClick(y: 5, MouseFlags.LeftButtonClicked));
    }

    [Fact]
    public void Thinking_SoApareceComAssistantStreamingVazio()
    {
        var streaming = new ChatMessage("a1", ChatRole.Assistant, string.Empty, Streaming: true);
        var lines = ChatFormatter.Format([streaming], 60, "...");

        Assert.Contains(lines, line => line.Text.Contains("pensando", StringComparison.Ordinal));

        var comTexto = ChatFormatter.Format(
            [new ChatMessage("a1", ChatRole.Assistant, "já veio texto", Streaming: true)],
            60,
            "...");
        Assert.DoesNotContain(comTexto, line => line.Text.Contains("pensando", StringComparison.Ordinal));
    }

    [Fact]
    public void Smoke_ComDriver_MontaDesenhaSemLancar()
    {
        Theme.EnsureRegistered();
        using var app = FakeDriver.CreateInitialized(width: 80, height: 24);
        var view = new ChatView();
        view.SetMessages(Conversa());
        var window = new Terminal.Gui.Views.Window { BorderStyle = null, ShadowStyle = null };
        window.Add(view);

        var token = app.Begin(window);
        try
        {
            app.LayoutAndDraw(true);
        }
        finally
        {
            if (token is not null)
            {
                app.End(token);
            }

            app.Dispose();
        }
    }
}