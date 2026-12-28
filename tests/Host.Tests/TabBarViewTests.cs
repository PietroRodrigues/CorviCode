// RF-10: lógica de clique das abas (TryHandle*) e layout uniforme dinâmico
// (ComputeLayout) — métodos puros, sem driver. FIX_TUI: contorno sutil,
// fechar com cor de fundo e largura igual entre abas (título truncado com
// "…" quando não cabe).
using CorviCode.Tui.State;
using CorviCode.Tui.Views;
using Terminal.Gui.Input;
using Xunit;
using Cst = Contracts.Constants.Constants;

namespace Host.Tests;

public class TabBarViewTests
{
    [Fact]
    public void CliqueNoCorpoAtivaAba()
    {
        var view = new TabBarView();
        var ativada = -1;
        view.TabClicked += (_, index) => ativada = index;

        var handled = view.TryHandleTabClick(2, tabWidth: 12, x: 3, MouseFlags.LeftButtonClicked);

        Assert.True(handled);
        Assert.Equal(2, ativada);
    }

    [Fact]
    public void CliqueNaZonaDeFecharFechaAba()
    {
        var view = new TabBarView();
        var fechada = -1;
        view.TabCloseClicked += (_, index) => fechada = index;

        // Largura 12: interior 1..10; " x " ocupa 8..10; borda direita 11.
        const int tabWidth = 12;
        var closeStart = tabWidth - 3 - 1;

        var handled = view.TryHandleTabClick(
            0, tabWidth, closeStart + 1, MouseFlags.LeftButtonClicked);

        Assert.True(handled);
        Assert.Equal(0, fechada);
    }

    [Fact]
    public void CliqueNaBordaDireitaAtivaAbaNaoFecha()
    {
        var view = new TabBarView();
        var fechada = -1;
        view.TabCloseClicked += (_, index) => fechada = index;

        const int tabWidth = 12;
        var handled = view.TryHandleTabClick(
            0, tabWidth, tabWidth - 1, MouseFlags.LeftButtonClicked);

        Assert.True(handled);
        Assert.Equal(-1, fechada);
    }

    [Fact]
    public void FlagsDiferentesNaoConcluemCLique()
    {
        var view = new TabBarView();
        var disparou = false;
        view.TabClicked += (_, _) => disparou = true;

        var handled = view.TryHandleTabClick(
            0, tabWidth: 12, x: 1, MouseFlags.WheeledUp);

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

    // ------------------------------------------------------------- layout

    private static TabBarView ViewComTitulos(params string[] titulos)
    {
        var view = new TabBarView();
        var tabs = SessionTabsState.Empty;
        foreach (var titulo in titulos)
        {
            tabs = SessionTabs.CreateDraft(
                tabs, Guid.NewGuid().ToString("N"), titulo);
        }

        view.SetTabs(tabs);
        return view;
    }

    [Fact]
    public void Layout_TodasAsAbasComMesmaLargura()
    {
        var view = ViewComTitulos("oi", "me escreva um poema sobre o outono", "x");
        var layout = view.ComputeLayout(availableWidth: 200);

        Assert.Equal(3, layout.Slots.Count);
        Assert.All(layout.Slots, slot => Assert.Equal(layout.Slots[0].Width, slot.Width));
    }

    [Fact]
    public void Layout_TituloQueNaoCabeEhTruncadoComEllipsis()
    {
        // Viewport apertado: 3 abas em 30 colunas → cada uma reduz e o título
        // longo é truncado com "…" no final.
        var view = ViewComTitulos("oi", "me escreva um poema sobre o outono", "x");
        var layout = view.ComputeLayout(availableWidth: 30);

        Assert.All(layout.Slots, slot => Assert.Equal(layout.Slots[0].Width, slot.Width));
        var longa = layout.Slots[1];
        Assert.EndsWith(Cst.TuiText.Ellipsis, longa.Label, StringComparison.Ordinal);
        Assert.True(
            longa.Prefix.Length + longa.Label.Length
            <= longa.Width - 2 - 3,
            "conteúdo deve caber no interior da aba");
    }

    [Fact]
    public void Layout_Dinamico_AbaMenorNaoInchaOPainel()
    {
        var view = ViewComTitulos("a", "b");
        var layout = view.ComputeLayout(availableWidth: 80);

        // Sem pressão de viewport: largura = necessidade do maior título
        // (todas uniformes), sem esticar para o espaço vazio.
        Assert.Equal(2, layout.Slots.Count);
        Assert.True(layout.Slots[0].Width < 80 - Cst.TuiLimits.TabNewButtonWidth);
        Assert.Equal(layout.Slots.Count * layout.Slots[0].Width, layout.TabsWidth);
    }

    [Fact]
    public void Layout_ReservaEspacoDoBotaoNovaAba()
    {
        var view = ViewComTitulos("sessão um", "sessão dois");
        var layout = view.ComputeLayout(availableWidth: 100);

        Assert.Equal(layout.Slots.Count * layout.Slots[0].Width, layout.NewButtonX);
        Assert.True(layout.NewButtonX + Cst.TuiLimits.TabNewButtonWidth <= 100);
    }
}