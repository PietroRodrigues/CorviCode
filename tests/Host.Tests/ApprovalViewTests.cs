// RF-08: aprovação — BT-10 (risco real), truncamento de 160, clique Y/N e
// BT-14 (precedência pura de ApprovalDecision).
using Contracts.Constants;
using CorviCode.Tui.State;
using CorviCode.Tui.Views;
using Terminal.Gui.Input;
using Xunit;
using Cst = Contracts.Constants.Constants;

namespace Host.Tests;

public class ApprovalViewTests
{
    private static PendingToolRequest Request(
        string input = "{}",
        string risk = Constants.TuiRisk.Write,
        bool requiresDecision = true) =>
        new("t1", "edit_file", input, requiresDecision, risk);

    [Theory]
    [InlineData(Constants.TuiRisk.ReadOnly, Constants.TuiText.ApprovalRiskReadOnly)]
    [InlineData(Constants.TuiRisk.Write, Constants.TuiText.ApprovalRiskWrite)]
    [InlineData(Constants.TuiRisk.Shell, Constants.TuiText.ApprovalRiskShell)]
    [InlineData("Outro", "")]
    public void RiskLabelBT10_RiscoRealDoCore(string risk, string expected)
    {
        Assert.Equal(expected, ApprovalView.RiskLabel(risk));
    }

    [Fact]
    public void Update_ExibeNomeRiscoRealETruncaEntrada()
    {
        var view = new ApprovalView();
        var longInput = new string('x', Cst.TuiLimits.ApprovalInputChars + 50);

        view.Update(Request(input: longInput));

        Assert.True(view.Visible);
        Assert.Contains("edit_file", view.DetailText, StringComparison.Ordinal);
        Assert.Contains(Cst.TuiText.ApprovalRiskWrite, view.DetailText, StringComparison.Ordinal);

        var input = view.InputText.Trim();
        Assert.True(input.Length <= Cst.TuiLimits.ApprovalInputChars + 1); // + reticências
        Assert.EndsWith(Cst.TuiText.Ellipsis, input, StringComparison.Ordinal);
        Assert.DoesNotContain("\n", view.InputText, StringComparison.Ordinal);
    }

    [Fact]
    public void Update_SemRequest_Oculta()
    {
        var view = new ApprovalView();
        view.Update(Request());
        Assert.True(view.Visible);

        view.Update(null);
        Assert.False(view.Visible);
    }

    [Fact]
    public void CliqueNoY_DisparaAprovacao()
    {
        var view = new ApprovalView();
        view.Update(Request());
        bool? decisão = null;
        view.DecisionClicked += (_, ok) => decisão = ok;

        view.TryHandleHintClick(HintApproveIndex(), MouseFlags.LeftButtonClicked);

        Assert.True(decisão);
    }

    [Fact]
    public void CliqueNoN_DisparaNegacao()
    {
        var view = new ApprovalView();
        view.Update(Request());
        bool? decisão = null;
        view.DecisionClicked += (_, ok) => decisão = ok;

        view.TryHandleHintClick(HintDenyIndex(), MouseFlags.LeftButtonClicked);

        Assert.False(decisão);
    }

    [Fact]
    public void CliqueComOutrasFlags_Ignora()
    {
        var view = new ApprovalView();
        view.Update(Request());
        var disparou = false;
        view.DecisionClicked += (_, _) => disparou = true;

        var handled = view.TryHandleHintClick(3, MouseFlags.WheeledUp);

        Assert.False(handled);
        Assert.False(disparou);
    }

    // O hint renderizado é " [Y] aprovar   [N/Esc] negar"; os índices abaixo
    // reproduzem o mesmo cálculo de TryHandleHintClick (sem reflection).
    private static string HintText => $" {Cst.TuiText.ApprovalModalHint}";

    private static int HintApproveIndex() => HintText.IndexOf("[Y]", StringComparison.OrdinalIgnoreCase) + 1;

    private static int HintDenyIndex() => HintText.IndexOf("[N", StringComparison.OrdinalIgnoreCase) + 1;

    // BT-14: precedência absoluta das teclas de aprovação (regra pura).
    [Fact]
    public void ApprovalDecision_PrecedenciaAbsoluta()
    {
        // Sem pendência: qualquer tecla segue o fluxo normal.
        Assert.Equal(ApprovalKeyResult.None, ApprovalDecision.Evaluate(hasPending: false, yKey: true, nOrEscKey: true));

        // Com pendência: y vence (mesmo se n/Esc também viessem — irrelevante),
        // n/Esc nega, resto não decide.
        Assert.Equal(ApprovalKeyResult.Approve, ApprovalDecision.Evaluate(true, yKey: true, nOrEscKey: false));
        Assert.Equal(ApprovalKeyResult.Deny, ApprovalDecision.Evaluate(true, yKey: false, nOrEscKey: true));
        Assert.Equal(ApprovalKeyResult.None, ApprovalDecision.Evaluate(true, yKey: false, nOrEscKey: false));
    }
}