// RNF-07: decisão pura do Ctrl+C (contrato §4 do docs/BacklogTUI.md,
// paridade com ctrlC.ts da OpenTUI: screen > input > cancel > none).
using CorviCode.Tui.State;
using Xunit;

namespace Host.Tests;

public class CtrlCDecisionTests
{
    [Fact]
    public void SelecaoDeTela_Copia()
    {
        Assert.Equal(
            CtrlCAction.Copy,
            CtrlCDecision.Evaluate("texto da tela", null, busy: false));
    }

    [Fact]
    public void SelecaoDeTela_CopiaMesmoBusy()
    {
        // Seleção tem prioridade máxima — até sobre o cancelamento.
        Assert.Equal(
            CtrlCAction.Copy,
            CtrlCDecision.Evaluate("seleção", null, busy: true));
    }

    [Fact]
    public void SemTelaComSelecaoNoInput_Copia()
    {
        Assert.Equal(
            CtrlCAction.Copy,
            CtrlCDecision.Evaluate(null, "texto do prompt", busy: false));
    }

    [Fact]
    public void SemSelecaoBusy_Cancela()
    {
        Assert.Equal(
            CtrlCAction.Cancel,
            CtrlCDecision.Evaluate(null, null, busy: true));
    }

    [Fact]
    public void SemSelecaoOcioso_None()
    {
        // Nunca encerra: o usuário é orientado a usar /sair.
        Assert.Equal(
            CtrlCAction.None,
            CtrlCDecision.Evaluate(null, null, busy: false));
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("   ")]
    public void SelecaoEmBranco_ContaComoAusente(string selection)
    {
        Assert.Equal(
            CtrlCAction.Cancel,
            CtrlCDecision.Evaluate(selection, selection, busy: true));
        Assert.Equal(
            CtrlCAction.None,
            CtrlCDecision.Evaluate(selection, selection, busy: false));
    }
}