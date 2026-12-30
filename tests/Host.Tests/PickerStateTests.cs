// Testes do seletor sobreposto: filtro, navegação e escolha corrente.
using CorviCode.Tui.State;
using Xunit;

namespace Host.Tests;

public class PickerStateTests
{
    private static readonly IReadOnlyList<PickerItem> Itens =
    [
        new("alpha", "Alpha", "ativo"),
        new("beta", "Beta", string.Empty),
        new("gamma", "Gamma", string.Empty)
    ];

    private static PickerState Open(IReadOnlyList<PickerItem>? items = null) =>
        PickerState.OpenWith("Título", PickerKind.Sessions, items ?? Itens);

    [Fact]
    public void Filter_Vazio_MostraTudo()
    {
        Assert.Equal(3, Open().VisibleItems.Count);
    }

    [Fact]
    public void Filter_PorRotuloEId_CaseInsensitive()
    {
        var state = Open().WithQuery("AL");

        Assert.Single(state.VisibleItems);
        Assert.Equal("alpha", state.VisibleItems[0].Id);

        var porId = Open().WithQuery("gam");
        Assert.Equal("gamma", porId.VisibleItems[0].Id);
    }

    [Fact]
    public void WithQuery_ReiniciaIndice()
    {
        var moved = Open().Moved(2);
        Assert.Equal(2, moved.Index);

        var filtered = moved.WithQuery("be");
        Assert.Equal(0, filtered.Index);
    }

    [Fact]
    public void Moved_EscoadaNasDuasDirecoes()
    {
        var state = Open();

        Assert.Equal(1, state.Moved(1).Index);
        Assert.Equal(2, state.Moved(2).Index);
        Assert.Equal(0, state.Moved(3).Index);
        Assert.Equal(2, state.Moved(-1).Index);
    }

    [Fact]
    public void Moved_SemItens_FicaZero()
    {
        var vazio = Open([]);

        Assert.Equal(0, vazio.Moved(1).Index);
        Assert.Null(vazio.Current);
    }

    [Fact]
    public void Current_RespeitaFiltroEEscolheItem()
    {
        var state = Open().WithQuery("gam");

        Assert.Equal("gamma", state.Current?.Id);
    }

    [Fact]
    public void Info_NaoFiltraPorDigito()
    {
        var info = PickerState.OpenWith("Info", PickerKind.Info, Itens);

        Assert.Equal(3, info.WithQuery("xyz").VisibleItems.Count);
    }

    [Fact]
    public void Closed_EstadoInicialFechado()
    {
        Assert.False(PickerState.Closed.Open);
        Assert.Equal(PickerKind.None, PickerState.Closed.Kind);
    }

    [Fact]
    public void PickerKind_SemModels_SelecaoDeModelosNaoEPicker()
    {
        // FIX_TUI_MENU §6: a seleção de modelos vive dentro do menu
        // integrado; o picker independente permanece para SESSÕES (Ctrl+O),
        // informação e listas estáticas — não existe um segundo sistema de
        // troca de modelos.
        Assert.DoesNotContain("Models", Enum.GetNames<PickerKind>(), StringComparer.Ordinal);
        Assert.Contains("Sessions", Enum.GetNames<PickerKind>(), StringComparer.Ordinal);
    }
}