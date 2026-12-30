// ToastView (FIX_TUI_MENU §8, Etapa 5): notificação flutuante não modal no
// canto superior direito — não ocupa espaço do layout vertical, não move o
// chat, não recebe foco e nunca excede os limites da tela. Sanidade base
// com FakeDriver; a matriz completa com as demais views chega na Etapa 7
// (doc §10 "ToastView dentro dos limites da tela").
using CorviCode.Tui;
using CorviCode.Tui.App;
using CorviCode.Tui.Services;
using CorviCode.Tui.Views;
using Terminal.Gui.App;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;
using Xunit;

namespace Host.Tests;

public class ToastViewTests : IDisposable
{
    private readonly IApplication _app;
    private readonly Window _root = new() { BorderStyle = null, ShadowStyle = null };
    private readonly ChatView _chat = new();
    private readonly ToastView _toast = new();
    private readonly SessionToken? _token;
    private readonly int _width;
    private readonly int _height;

    public ToastViewTests(int width = 100, int height = 30)
    {
        _width = width;
        _height = height;
        Theme.EnsureRegistered();
        _app = FakeDriver.CreateInitialized(width: width, height: height);
        TerminalGuiLayout.Apply(
            _root,
            new TabBarView(),
            _chat,
            new InputView(),
            new StatusBarView(),
            new ApprovalView(),
            new CommandMenuView(),
            _toast);
        _token = _app.Begin(_root);
        _app.LayoutAndDraw(true);
    }

    [Fact]
    public void Toast_OcultoPorPadrao_NaoRecebeFoco()
    {
        Assert.False(_toast.Visible);
        Assert.False(_toast.CanFocus);
    }

    [Fact]
    public void Toast_Exibido_DentroDosLimitesNoCantoSuperiorDireito()
    {
        TerminalGuiLayout.ShowToast(_root, _toast, "Em breve", "Mensagem curta.");
        _app.LayoutAndDraw(true);

        Assert.True(_toast.Visible);

        // Dentro da tela, colado ao canto superior direito (abaixo da tab
        // bar, linha 0): X + Width encosta na margem direita.
        Assert.True(_toast.Frame.X >= 0);
        Assert.Equal(_width - 1, _toast.Frame.X + _toast.Frame.Width);
        Assert.Equal(1, _toast.Frame.Y);
        Assert.True(_toast.Frame.Height >= 3);
        Assert.True(_toast.Frame.Y + _toast.Frame.Height <= _height);
    }

    [Fact]
    public void Toast_NaoMoveOChat_NaoOcupaEspacoDoLayout()
    {
        var chatAntes = _chat.Frame;

        TerminalGuiLayout.ShowToast(_root, _toast, "Em breve", "Mensagem curta.");
        _app.LayoutAndDraw(true);

        // Flutuante: o chat (e o fluxo vertical como um todo) não se move.
        Assert.Equal(chatAntes, _chat.Frame);
    }

    [Fact]
    public void Toast_MensagemLonga_QuebraSemExcederTela()
    {
        var longa = string.Join(' ',
            Enumerable.Repeat("palavra", 60));

        TerminalGuiLayout.ShowToast(_root, _toast, "Aviso", longa);
        _app.LayoutAndDraw(true);

        // Nunca excede os limites da tela em nenhuma resolução.
        Assert.True(_toast.Frame.X >= 0);
        Assert.True(_toast.Frame.X + _toast.Frame.Width <= _width);
        Assert.True(_toast.Frame.Y + _toast.Frame.Height <= _height);

        // Mensagem adaptada à largura disponível (quebrada em linhas).
        Assert.True(_toast.Frame.Height >= 4);
        Assert.True(_toast.Frame.Width <= _width);
    }

    // --------------------------------------- FIX_TUI_MENU_CONT P2: corrida

    [Fact]
    public void Gate_CadaOpenAbreGeracaoNovaEAntigaDeixaDeSerCorrente()
    {
        var gate = new NotificationGate();

        var primeira = gate.Open();
        var segunda = gate.Open();

        Assert.NotEqual(primeira, segunda);
        Assert.False(gate.IsCurrent(primeira));
        Assert.True(gate.IsCurrent(segunda));
    }

    [Fact]
    public void Gate_MultiplasNotificacoesConsecutivas_ApenasUltimaECorrente()
    {
        var gate = new NotificationGate();
        var geracoes = Enumerable.Range(0, 5).Select(_ => gate.Open()).ToList();

        for (var indice = 0; indice < geracoes.Count; indice++)
        {
            Assert.Equal(
                indice == geracoes.Count - 1,
                gate.IsCurrent(geracoes[indice]));
        }
    }

    [Fact]
    public void Toast_CallbackAntigoNaoOcultaNotificacaoNova()
    {
        var gate = new NotificationGate();

        // Exibir toast A (geração 1).
        var geracaoA = gate.Open();
        TerminalGuiLayout.ShowToast(_root, _toast, "A", "Notificação A.");
        _app.LayoutAndDraw(true);
        Assert.True(_toast.Visible);

        // Exibir toast B antes da expiração de A: B substitui A (geração 2).
        var geracaoB = gate.Open();
        TerminalGuiLayout.ShowToast(_root, _toast, "B", "Notificação B.");
        _app.LayoutAndDraw(true);
        Assert.True(_toast.Visible);

        // Simular a execução do callback ANTIGO (timer de A dispara atrasado):
        // ele capturou a geração A e só oculta se ainda for a corrente —
        // exatamente o corpo do callback de expiração no TuiApplication.
        if (gate.IsCurrent(geracaoA))
        {
            TerminalGuiLayout.HideToast(_toast);
        }

        _app.LayoutAndDraw(true);
        Assert.True(_toast.Visible); // B continua visível.

        // Simular a expiração de B: geração corrente → oculta B.
        if (gate.IsCurrent(geracaoB))
        {
            TerminalGuiLayout.HideToast(_toast);
        }

        _app.LayoutAndDraw(true);
        Assert.False(_toast.Visible); // somente B é ocultado.
    }

    [Theory]
    [InlineData(60, 18)]
    [InlineData(80, 24)]
    public void Toast_ResolucoesPequenas_NuncaExcedeLimites(int width, int height)
    {
        using var small = ToastAt(width, height);

        TerminalGuiLayout.ShowToast(
            small.Root, small.Toast, "Em breve",
            "Esta funcionalidade estará disponível futuramente.");
        small.App.LayoutAndDraw(true);

        Assert.True(small.Toast.Frame.X >= 0);
        Assert.True(small.Toast.Frame.X + small.Toast.Frame.Width <= width);
        Assert.True(small.Toast.Frame.Y + small.Toast.Frame.Height <= height);
    }

    private sealed class SmallHarness(
        IApplication app,
        Window root,
        ToastView toast,
        SessionToken? token) : IDisposable
    {
        public IApplication App { get; } = app;
        public Window Root { get; } = root;
        public ToastView Toast { get; } = toast;

        public void Dispose()
        {
            if (token is not null)
            {
                App.End(token!);
            }

            App.Dispose();
        }
    }

    private SmallHarness ToastAt(int width, int height)
    {
        Theme.EnsureRegistered();
        var app = FakeDriver.CreateInitialized(width: width, height: height);
        var root = new Window { BorderStyle = null, ShadowStyle = null };
        var toast = new ToastView();
        TerminalGuiLayout.Apply(
            root,
            new TabBarView(),
            new ChatView(),
            new InputView(),
            new StatusBarView(),
            new ApprovalView(),
            new CommandMenuView(),
            toast);
        var token = app.Begin(root);
        app.LayoutAndDraw(true);
        return new SmallHarness(app, root, toast, token);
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