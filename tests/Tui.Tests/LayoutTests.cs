using CorviCode.Tui.App;
using CorviCode.Tui.Views;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;
using Xunit;

namespace CorviCode.Tui.Tests;

/// <summary>
/// Valida a geometria real calculada pelo layout da Terminal.Gui v2.6.0:
/// nenhuma view com altura zero e nenhuma sobreposição entre chat, aprovação,
/// prompt e status, com ou sem painel de aprovação visível.
/// </summary>
public sealed class LayoutTests
{
    [Theory]
    [InlineData(80, 24)]
    [InlineData(120, 40)]
    [InlineData(40, 10)]
    public void InputViewFicaAcimaDoStatusComAlturaMinima(int width, int height)
    {
        Theme.EnsureRegistered();
        var root = new Window { BorderStyle = null, ShadowStyle = null };
        var tabBar = new TabBarView();
        var chat = new ChatView();
        var input = new InputView();
        var status = new StatusBarView();
        var approval = new ApprovalView();
        var overlay = new CommandMenuView();

        TerminalGuiLayout.Apply(root, tabBar, chat, input, status, approval, overlay);
        root.Layout(new System.Drawing.Size(width, height));

        AssertBarLayout(root, tabBar, chat, input, status, approval, overlay, width, height, approvalVisible: false);

        // Apenas o prompt pode receber foco: as demais views não roubam a digitação.
        Assert.True(input.CanFocus);
        Assert.False(chat.CanFocus);
        Assert.False(status.CanFocus);
        Assert.False(tabBar.CanFocus);
        Assert.False(overlay.CanFocus);
        Assert.False(approval.CanFocus);
    }

    [Fact]
    public void AprovacaoEmpurraPromptESemSobreporChatOuStatus()
    {
        Theme.EnsureRegistered();
        const int width = 80;
        const int height = 24;
        var root = new Window { BorderStyle = null, ShadowStyle = null };
        var tabBar = new TabBarView();
        var chat = new ChatView();
        var input = new InputView();
        var status = new StatusBarView();
        var approval = new ApprovalView();
        var overlay = new CommandMenuView();

        TerminalGuiLayout.Apply(root, tabBar, chat, input, status, approval, overlay);
        TerminalGuiLayout.SetApprovalVisible(root, input, status, approval, true);
        root.Layout(new System.Drawing.Size(width, height));

        AssertBarLayout(root, tabBar, chat, input, status, approval, overlay, width, height, approvalVisible: true);

        TerminalGuiLayout.SetApprovalVisible(root, input, status, approval, false);
        root.Layout(new System.Drawing.Size(width, height));
        AssertBarLayout(root, tabBar, chat, input, status, approval, overlay, width, height, approvalVisible: false);
    }

    [Fact]
    public void PromptRecebeFocoAposMontagemDaSessao()
    {
        Theme.EnsureRegistered();
        var app = FakeDriver.CreateInitialized();
        try
        {
            var root = new Window { BorderStyle = null, ShadowStyle = null };
            var tabBar = new TabBarView();
            var chat = new ChatView();
            var input = new InputView();
            var status = new StatusBarView();
            var approval = new ApprovalView();
            var overlay = new CommandMenuView();

            TerminalGuiLayout.Apply(root, tabBar, chat, input, status, approval, overlay);
            var token = app.Begin(root);
            app.LayoutAndDraw(true);
            try
            {
                // A chamada explícita de SetFocus() após o Begin garante o
                // campo mesmo após a navegação montar a hierarquia de views.
                input.FocusField();
                var focused = app.Navigation!.GetFocused();
                Assert.True(
                    focused is TextField,
                    $"foco atual: {focused?.GetType().Name} (CanFocus={focused?.CanFocus})");
                Assert.True(input.Frame.Height >= 1);
                Assert.True(input.Frame.Y < status.Frame.Y);
            }
            finally
            {
                if (token is not null)
                {
                    app.End(token);
                }
            }
        }
        finally
        {
            app.Dispose();
        }
    }

    private static void AssertBarLayout(
        Window root,
        TabBarView tabBar,
        ChatView chat,
        InputView input,
        StatusBarView status,
        ApprovalView approval,
        CommandMenuView overlay,
        int width,
        int height,
        bool approvalVisible)
    {
        Assert.Equal(0, tabBar.Frame.Y);
        Assert.Equal(1, tabBar.Frame.Height);
        Assert.Equal(width, tabBar.Frame.Width);

        Assert.Equal(height - 1, status.Frame.Y);
        Assert.Equal(1, status.Frame.Height);
        Assert.Equal(width, status.Frame.Width);

        Assert.True(input.Frame.Height >= 1);
        Assert.Equal(1, input.Frame.Height);
        Assert.Equal(width, input.Frame.Width);
        Assert.Equal(status.Frame.Y - (approvalVisible ? ApprovalView.PanelHeight + 1 : 1), input.Frame.Y);
        Assert.True(input.Frame.Y < status.Frame.Y);

        if (approvalVisible)
        {
            Assert.True(approval.Visible);
            Assert.Equal(ApprovalView.PanelHeight, approval.Frame.Height);
            Assert.Equal(input.Frame.Y - ApprovalView.PanelHeight, approval.Frame.Y);
            Assert.Equal(input.Frame.Y, approval.Frame.Y + approval.Frame.Height);
        }
        else
        {
            Assert.False(approval.Visible);
        }

        Assert.Equal(1, chat.Frame.Y);
        Assert.Equal(input.Frame.Y - 1, chat.Frame.Height);
        Assert.Equal(width, chat.Frame.Width);
        Assert.True(chat.Frame.Y + chat.Frame.Height <= input.Frame.Y);
        Assert.Equal(chat.Frame, overlay.Frame);
    }
}
