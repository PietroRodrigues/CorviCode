// RF-10: lógica de clique das abas (TryHandle*) — port dos cenários do
// MouseInteractionTests perdido na limpeza; sem driver (métodos puros).
using CorviCode.Tui.State;
using CorviCode.Tui.Views;
using Terminal.Gui.Input;
using Xunit;

namespace Host.Tests;

public class TabBarViewTests
{
    private const string CloseSuffix = " × ";

    [Fact]
    public void CliqueNoCorpoAtivaAba()
    {
        var view = new TabBarView();
        var ativada = -1;
        view.TabClicked += (_, index) => ativada = index;

        var handled = view.TryHandleTabClick(2, " 3·sessão-longa × ", CloseSuffix, x: 3, MouseFlags.LeftButtonClicked);

        Assert.True(handled);
        Assert.Equal(2, ativada);
    }

    [Fact]
    public void CliqueNoFinalFechaAba()
    {
        var view = new TabBarView();
        var fechada = -1;
        view.TabCloseClicked += (_, index) => fechada = index;

        var text = " 1·abc × ";
        var closeStart = text.Length - CloseSuffix.Length;
        var handled = view.TryHandleTabClick(0, text, CloseSuffix, closeStart + 1, MouseFlags.LeftButtonClicked);

        Assert.True(handled);
        Assert.Equal(0, fechada);
    }

    [Fact]
    public void FlagsDiferentesNaoConcluemCLique()
    {
        var view = new TabBarView();
        var disparou = false;
        view.TabClicked += (_, _) => disparou = true;

        var handled = view.TryHandleTabClick(0, " 1·a × ", CloseSuffix, x: 1, MouseFlags.WheeledUp);

        Assert.False(handled);
        Assert.False(disparou);
    }

    [Fact]
    public void BotaoNovaAbaDisparaEvento()
    {
        var view = new TabBarView();
        var novo = 0;
        view.NewTabClicked += (_, _) => novo++;

        Assert.True(view.TryHandleNewTabClick(MouseFlags.LeftButtonClicked));
        Assert.False(view.TryHandleNewTabClick(MouseFlags.RightButtonClicked));
        Assert.Equal(1, novo);
    }

    [Fact]
    public void SetTabsReconstruiSemLancar()
    {
        var view = new TabBarView();
        var tabs = SessionTabs.CreateDraft(SessionTabsState.Empty, Guid.NewGuid().ToString("N"), "New session");
        tabs = SessionTabs.CreateDraft(tabs, Guid.NewGuid().ToString("N"), "Outra");

        view.SetTabs(tabs);

        Assert.Equal(2, tabs.Tabs.Count);
    }
}