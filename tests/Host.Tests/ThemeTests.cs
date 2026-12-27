// RNF-05: registro idempotente dos schemes e aplicação nas views.
using CorviCode.Tui;
using Terminal.Gui.ViewBase;
using Xunit;

namespace Host.Tests;

public class ThemeTests
{
    private sealed class BareView : View
    {
    }

    [Fact]
    public void EnsureRegistered_Idempotente_EsquemasDisponiveis()
    {
        Theme.EnsureRegistered();
        Theme.EnsureRegistered(); // segunda vez não lança (guarda estática)

        Assert.NotNull(Theme.Dark);
        Assert.NotNull(Theme.AccentScheme);
    }

    [Fact]
    public void Apply_NasViews_NaoLanca()
    {
        Theme.EnsureRegistered();

        var view = new BareView();
        Theme.Apply(view);
        Theme.ApplyAccent(view);
    }

    [Fact]
    public void Paleta_SeletoresDaSecao3_1_Documentados()
    {
        // Contratos visuais §3.1: success/error dedicados existem na paleta
        // (BT-13: conferir equivalência quando os views forem reconstruídos).
        Theme.EnsureRegistered();

        Assert.NotEqual(Theme.Success, Theme.Error);
        Assert.NotEqual(Theme.Accent, Theme.Background);
    }
}