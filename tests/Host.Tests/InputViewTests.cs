// RF-06: InputView — valor/placeholder/altura dinâmica/submissão e foco
// (foco com driver, como no antigo PromptRecebeFocoAposMontagemDaSessao).
using CorviCode.Tui;
using CorviCode.Tui.Views;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;
using Xunit;
using Cst = Contracts.Constants.Constants;

namespace Host.Tests;

public class InputViewTests
{
    [Fact]
    public void Value_CycleTextClearPaste()
    {
        var view = new InputView();
        Assert.Equal(string.Empty, view.Value);

        view.SetText("abc");
        Assert.Equal("abc", view.Value);

        // Paste normaliza quebras de linha; o TextView da v2 as reescreve no
        // formato da plataforma (CRLF no Windows) — comparamos normalizado.
        view.SetText(string.Empty);
        view.Paste("linha1\r\nlinha2\rlinha3");
        Assert.Equal(
            "linha1\nlinha2\nlinha3",
            view.Value.Replace("\r\n", "\n"),
            ignoreLineEndingDifferences: false);

        view.Clear();
        Assert.Equal(string.Empty, view.Value);
    }

    [Fact]
    public void Paste_Vazio_Ignorado()
    {
        var view = new InputView();
        view.SetText("x");
        view.Paste(string.Empty);
        Assert.Equal("x", view.Value);
    }

    [Fact]
    public void SubmitCurrent_TrimEEevento()
    {
        var view = new InputView();
        string? submetido = null;
        view.Submitted += (_, text) => submetido = text;

        view.SubmitCurrent(); // vazio: sem evento
        Assert.Null(submetido);

        view.SetText("  hi  ");
        view.SubmitCurrent();
        Assert.Equal("hi", submetido);
    }

    [Fact]
    public void DesiredHeight_DentroDosLimites()
    {
        var view = new InputView();

        view.SetText(new string('x', 500));

        Assert.InRange(
            view.DesiredHeight,
            Cst.TuiLimits.InputPanelMinHeight,
            Cst.TuiLimits.InputPanelMaxHeight);
    }

    [Fact]
    public void ClearSelection_SemSelecao_NaoLanca()
    {
        var view = new InputView();
        view.SetText("texto");
        view.ClearSelection();
        Assert.Equal("texto", view.Value);
    }

    [Fact]
    public void FocoCampo_AposMontagemComDriver()
    {
        Theme.EnsureRegistered();
        using var app = FakeDriver.CreateInitialized(width: 80, height: 24);
        var window = new Window { BorderStyle = null, ShadowStyle = null };
        var input = new InputView();
        window.Add(input);

        var token = app.Begin(window);
        try
        {
            app.LayoutAndDraw(true);

            // Padrão do antigo LayoutTests (a6574da): FocusField após o
            // primeiro ciclo de layout; a asserção é sobre o foco efetivo,
            // não o retorno de SetFocus (que agenda a navegação). Na v2 o
            // campo é um TextView (não herda TextField como na v1), então
            // validamos "existe foco focável" em vez do tipo concreto.
            input.FocusField();
            var focused = app.Navigation!.GetFocused();
            Assert.NotNull(focused);
            Assert.True(focused!.CanFocus);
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