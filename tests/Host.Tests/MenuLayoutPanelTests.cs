// Sanidade do layout do menu integrado (FIX_TUI_MENU §4, Etapa 1): o menu
// participa do fluxo vertical real — aberto fica imediatamente abaixo do
// chat (sem sobreposição) e ancora acima do prompt; fechado ocupa altura
// zero e o chat recupera o espaço. A matriz completa de resoluções,
// redimensionamento, aprovação e ToastView chega na Etapa 7 (doc §10).
using CorviCode.Tui;
using CorviCode.Tui.App;
using CorviCode.Tui.Views;
using Terminal.Gui.App;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;
using Xunit;
using Cst = Contracts.Constants.Constants;

namespace Host.Tests;

public class MenuLayoutPanelTests : IDisposable
{
    private readonly IApplication _app;
    private readonly Window _root = new() { BorderStyle = null, ShadowStyle = null };
    private readonly TabBarView _tabBar = new();
    private readonly ChatView _chat = new();
    private readonly InputView _input = new();
    private readonly StatusBarView _status = new();
    private readonly ApprovalView _approval = new();
    private readonly CommandMenuView _menu = new();
    private readonly ToastView _toast = new();
    private readonly SessionToken? _token;

    private const int ChromeRows =
        Cst.TuiLimits.MenuBorderRows + Cst.TuiLimits.MenuHeaderLines + Cst.TuiLimits.MenuFooterRows;

    public MenuLayoutPanelTests(int width = 100, int height = 30)
    {
        Theme.EnsureRegistered();
        _app = FakeDriver.CreateInitialized(width: width, height: height);
        TerminalGuiLayout.Apply(
            _root, _tabBar, _chat, _input, _status, _approval, _menu, _toast);
        _token = _app.Begin(_root);
        _app.LayoutAndDraw(true);
    }

    [Fact]
    public void MenuFechado_ChatOcupaTodoOEspacoAteInput_SemSobreposicao()
    {
        Assert.False(_menu.Visible);
        Assert.Equal(0, _menu.Frame.Height);

        // Chat da linha 1 até o topo do input (aprovação oculta sem gap).
        Assert.Equal(1, _chat.Frame.Y);
        Assert.Equal(_input.Frame.Y, _chat.Frame.Y + _chat.Frame.Height);
    }

    [Fact]
    public void MenuAberto_ImediatamenteAbaixoDoChat_SemSobreposicao_AncoradoAcimaDoInput()
    {
        TerminalGuiLayout.AnchorMenu(_root, _approval, _menu, visible: true, itemRows: 5);
        _app.LayoutAndDraw(true);

        Assert.True(_menu.Visible);
        Assert.Equal(ChromeRows + 5, _menu.Frame.Height);

        // Menu imediatamente abaixo do chat: sem sobreposição.
        Assert.Equal(_chat.Frame.Y + _chat.Frame.Height, _menu.Frame.Y);

        // Fechado sobre o prompt (aprovação oculta): menu encosta no input.
        Assert.Equal(_input.Frame.Y, _menu.Frame.Y + _menu.Frame.Height);

        // Chat reduziu, mas mantém o espaço mínimo reservado.
        Assert.True(_chat.Frame.Height >= Cst.TuiLimits.MenuChatMinHeight);

        // Input e status permanecem visíveis no rodapé.
        Assert.InRange(
            _input.Frame.Height,
            Cst.TuiLimits.InputPanelMinHeight,
            Cst.TuiLimits.InputPanelMaxHeight);
        Assert.Equal(30 - Cst.TuiLimits.StatusBarHeight, _status.Frame.Y);
    }

    [Fact]
    public void MenuAbertoEPechado_ChatRecuperaImediatamenteOEspaco()
    {
        TerminalGuiLayout.AnchorMenu(_root, _approval, _menu, visible: true, itemRows: 5);
        _app.LayoutAndDraw(true);
        var chatComMenuAberto = _chat.Frame.Height;
        Assert.True(chatComMenuAberto < 30 - 1 - Cst.TuiLimits.StatusBarHeight -
            Cst.TuiLimits.InputPanelMinHeight);

        TerminalGuiLayout.AnchorMenu(_root, _approval, _menu, visible: false, itemRows: 0);
        _app.LayoutAndDraw(true);

        Assert.Equal(0, _menu.Frame.Height);
        Assert.Equal(_input.Frame.Y, _chat.Frame.Y + _chat.Frame.Height);
    }

    [Theory]
    [InlineData(80, 24)]
    [InlineData(60, 18)]
    public void ResolucoesPequenas_MenuDinamicoNaoCortaCromoInputNemStatus(int width, int height)
    {
        using var small = CreateSmall(width, height);

        var rows = TerminalGuiLayout.MenuRowsForHeight(
            small.Root, small.Input, small.Approval, itemCount: 10);
        Assert.InRange(rows, 0, Cst.TuiLimits.MenuMaxItemRows);

        TerminalGuiLayout.AnchorMenu(
            small.Root, small.Approval, small.Menu, visible: true, itemRows: rows);
        small.Layout();

        // Sem sobreposição: chat termina onde o menu começa.
        Assert.Equal(small.Chat.Frame.Y + small.Chat.Frame.Height, small.Menu.Frame.Y);

        // O menu cabe entre o chat e o prompt (não estoura o rodapé).
        Assert.True(small.Menu.Frame.Y + small.Menu.Frame.Height <= small.Input.Frame.Y);

        // O chat mantém o piso mínimo reservado (§4: em telas pequenas o
        // menu cede linhas de item, nunca o histórico).
        Assert.True(small.Chat.Frame.Height >= Cst.TuiLimits.MenuChatMinHeight);

        // Input sempre visível e status sempre no rodapé.
        Assert.InRange(
            small.Input.Frame.Height,
            Cst.TuiLimits.InputPanelMinHeight,
            Cst.TuiLimits.InputPanelMaxHeight);
        Assert.Equal(height - Cst.TuiLimits.StatusBarHeight, small.Status.Frame.Y);
    }

    // --------------------------------------- FIX_TUI_MENU_CONT P2: orçamento

    [Fact]
    public void Render_OrcamentoDeLinhasRespeitadoExatamente()
    {
        // O orçamento do layout é respeitado EXATAMENTE pela view
        // (FIX_TUI_MENU_CONT P2 / AC-06): null = teto padrão, 0 = nenhuma
        // linha de item (nunca "ausência de limite"), positivo = limite.
        // Contagem observável: cabeçalho (2 labels) + 2 labels por linha de
        // item + rodapé (1 label).
        Theme.EnsureRegistered();
        var view = new CommandMenuView();
        var items = Enumerable.Range(1, 15)
            .Select(i => new CommandMenuItem($"id{i}", $"cmd{i}", $"Item {i}", string.Empty))
            .ToList();

        view.Render("T", "/t", items, 0, "footer", string.Empty, null);
        Assert.Equal(23, view.SubViews.Count); // teto padrão: 10 itens

        view.Render("T", "/t", items, 0, "footer", string.Empty, 10);
        Assert.Equal(23, view.SubViews.Count);

        view.Render("T", "/t", items, 0, "footer", string.Empty, 5);
        Assert.Equal(13, view.SubViews.Count);

        view.Render("T", "/t", items, 0, "footer", string.Empty, 1);
        Assert.Equal(5, view.SubViews.Count);

        view.Render("T", "/t", items, 0, "footer", string.Empty, 0);
        Assert.Equal(3, view.SubViews.Count); // AC-06: nenhuma linha de item

        // Sem resultados reais: mensagem quando há orçamento; cedida no zero
        // (o rodapé nunca ultrapassa a altura do menu).
        view.Render("T", "/t", [], 0, "footer", string.Empty, null);
        Assert.Equal(5, view.SubViews.Count);

        view.Render("T", "/t", [], 0, "footer", string.Empty, 0);
        Assert.Equal(3, view.SubViews.Count);
    }

    [Theory]
    [InlineData(40, 12)]
    public void ResolucaoCritica_EspaçoZeroParaItens_CromoInputStatusIntactos(int width, int height)
    {
        // Menor resolução testada (abaixo das cobertas por §10): o espaço
        // disponível para itens é ZERO — o menu cede todas as linhas, mas
        // cromo, input e status permanecem intactos e sem sobreposição.
        using var small = CreateSmall(width, height);

        var rows = TerminalGuiLayout.MenuRowsForHeight(
            small.Root, small.Input, small.Approval, itemCount: 10);
        Assert.Equal(0, rows);

        TerminalGuiLayout.AnchorMenu(
            small.Root, small.Approval, small.Menu, visible: true, itemRows: rows);
        small.Layout();

        // Altura do menu = cromo apenas (sem linhas de item).
        Assert.Equal(ChromeRows, small.Menu.Frame.Height);

        // Input sempre visível e status sempre no rodapé.
        Assert.InRange(
            small.Input.Frame.Height,
            Cst.TuiLimits.InputPanelMinHeight,
            Cst.TuiLimits.InputPanelMaxHeight);
        Assert.Equal(height - Cst.TuiLimits.StatusBarHeight, small.Status.Frame.Y);

        // Sem sobreposição: o menu encosta no topo do input, abaixo da tab.
        Assert.Equal(small.Input.Frame.Y, small.Menu.Frame.Y + small.Menu.Frame.Height);
        Assert.True(small.Menu.Frame.Y >= 1);
    }

    [Fact]
    public void AprovacaoVisivelComMenuAberto_SemColisoesVerticais()
    {
        TerminalGuiLayout.SetApprovalVisible(
            _root, _input, _status, _approval, visible: true);
        TerminalGuiLayout.AnchorMenu(_root, _approval, _menu, visible: true, itemRows: 5);
        _app.LayoutAndDraw(true);

        // Ordem vertical real: chat → menu → aprovação → input → status.
        Assert.Equal(ApprovalView.PanelHeight, _approval.Frame.Height);
        Assert.Equal(_approval.Frame.Y + ApprovalView.PanelHeight, _input.Frame.Y);
        Assert.Equal(_menu.Frame.Y + _menu.Frame.Height, _approval.Frame.Y);
        Assert.Equal(_chat.Frame.Y + _chat.Frame.Height, _menu.Frame.Y);
    }

    [Fact]
    public void MenuAlturaDinamica_CresceComItens()
    {
        TerminalGuiLayout.AnchorMenu(_root, _approval, _menu, visible: true, itemRows: 3);
        _app.LayoutAndDraw(true);
        var pequeno = _menu.Frame.Height;

        TerminalGuiLayout.AnchorMenu(_root, _approval, _menu, visible: true, itemRows: 10);
        _app.LayoutAndDraw(true);
        var grande = _menu.Frame.Height;

        Assert.Equal(ChromeRows + 3, pequeno);
        Assert.Equal(ChromeRows + 10, grande);
        Assert.True(grande > pequeno);
    }

    [Fact]
    public void Redimensionamento_TerminalMenor_ReancoracaoMantemLayoutConsistente()
    {
        TerminalGuiLayout.AnchorMenu(_root, _approval, _menu, visible: true, itemRows: 10);
        _app.LayoutAndDraw(true);
        Assert.Equal(ChromeRows + 10, _menu.Frame.Height);

        // Forma oficial da v2 de simular resize (IDriver.SetScreenSize —
        // recomendada pela documentação para testes).
        _app.Driver!.SetScreenSize(60, 18);
        _root.SetNeedsLayout();
        _app.LayoutAndDraw(true);

        Assert.Equal(60, _root.Frame.Width);
        Assert.Equal(18, _root.Frame.Height);

        // Reancoragem com a geometria nova (o que o OnDriverSizeChanged do
        // TuiApplication dispara): o menu cede linhas de item e nunca
        // excede o espaço disponível.
        var rows = TerminalGuiLayout.MenuRowsForHeight(_root, _input, _approval, 10);
        TerminalGuiLayout.AnchorMenu(_root, _approval, _menu, visible: true, itemRows: rows);
        _app.LayoutAndDraw(true);

        // Sem sobreposição: chat → menu → input, com o piso do chat intacto.
        Assert.Equal(_chat.Frame.Y + _chat.Frame.Height, _menu.Frame.Y);
        Assert.Equal(_input.Frame.Y, _menu.Frame.Y + _menu.Frame.Height);
        Assert.True(_menu.Frame.Y >= 1);
        Assert.True(_chat.Frame.Height >= Cst.TuiLimits.MenuChatMinHeight);
    }

    private sealed class SmallHarness(
        IApplication app,
        Window root,
        ChatView chat,
        InputView input,
        StatusBarView status,
        ApprovalView approval,
        CommandMenuView menu,
        SessionToken? token) : IDisposable
    {
        public IApplication App { get; } = app;
        public Window Root { get; } = root;
        public ChatView Chat { get; } = chat;
        public InputView Input { get; } = input;
        public StatusBarView Status { get; } = status;
        public ApprovalView Approval { get; } = approval;
        public CommandMenuView Menu { get; } = menu;

        public void Layout() => App.LayoutAndDraw(true);

        public void Dispose()
        {
            if (token is not null)
            {
                App.End(token!);
            }

            App.Dispose();
        }
    }

    private static SmallHarness CreateSmall(int width, int height)
    {
        Theme.EnsureRegistered();
        var app = FakeDriver.CreateInitialized(width: width, height: height);
        var root = new Window { BorderStyle = null, ShadowStyle = null };
        var chat = new ChatView();
        var input = new InputView();
        var status = new StatusBarView();
        var approval = new ApprovalView();
        var menu = new CommandMenuView();
        TerminalGuiLayout.Apply(
            root, new TabBarView(), chat, input, status, approval, menu, new ToastView());
        var token = app.Begin(root);
        app.LayoutAndDraw(true);
        return new SmallHarness(app, root, chat, input, status, approval, menu, token);
    }

    public void Dispose()
    {
        if (_token is not null)
        {
            _app.End(_token!);
        }

        _app.Dispose();
    }
}