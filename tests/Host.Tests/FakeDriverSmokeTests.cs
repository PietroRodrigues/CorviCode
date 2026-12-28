// RNF-06: fumaça da infra de testes — o FakeDriver inicializa um app v2
// determinístico (80x24) e uma view se monta sem console real.
using CorviCode.Tui;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;
using Xunit;

namespace Host.Tests;

public class FakeDriverSmokeTests
{
    [Fact]
    public void CreateInitialized_AppComTamanhoDeterministico()
    {
        using var app = FakeDriver.CreateInitialized(width: 100, height: 30);

        Assert.NotNull(app);
        Assert.Equal(100, app.Screen.Width);
        Assert.Equal(30, app.Screen.Height);
    }

    [Fact]
    public void ViewComTema_LayoutAndDrawSemDriverReal()
    {
        Theme.EnsureRegistered();
        using var app = FakeDriver.CreateInitialized();

        var window = new Window { Title = "t", Width = 10, Height = 5 };
        window.Add(new Label { Text = "x", X = 0, Y = 0 });
        Theme.Apply(window);

        // Padrão da referência (LayoutTests de a6574da): Begin + LayoutAndDraw
        // + End montam e desenham a hierarquia sem console real.
        var token = app.Begin(window);
        Assert.NotNull(token);
        app.LayoutAndDraw(true);
        app.End(token!);
    }
}