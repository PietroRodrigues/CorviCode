using CorviCode.Tui.State;
using Terminal.Gui.Drawing;
using Terminal.Gui.Input;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;
using Cst = Contracts.Constants.Constants;

namespace CorviCode.Tui.Views;

public sealed class ApprovalView : View
{
    public const int PanelHeight = 6;

    private readonly Label _title = new()
    {
        X = Pos.Absolute(1),
        Y = Pos.Absolute(0),
        Width = Dim.Fill(1),
        Height = Dim.Absolute(1)
    };

    private readonly Label _detail = new()
    {
        X = Pos.Absolute(1),
        Y = Pos.Absolute(1),
        Width = Dim.Fill(1),
        Height = Dim.Absolute(1)
    };

    private readonly Label _input = new()
    {
        X = Pos.Absolute(1),
        Y = Pos.Absolute(2),
        Width = Dim.Fill(1),
        Height = Dim.Absolute(1)
    };

    private readonly Label _hint = new()
    {
        X = Pos.Absolute(1),
        Y = Pos.Absolute(3),
        Width = Dim.Fill(1),
        Height = Dim.Absolute(1)
    };

    public event EventHandler<bool>? DecisionClicked;

    public ApprovalView()
    {
        CanFocus = false;
        Visible = false;
        BorderStyle = LineStyle.Single;
        Theme.Apply(this);
        Theme.ApplyAccent(_title);
        Theme.Apply(_detail);
        Theme.Apply(_input);
        Theme.ApplyAccent(_hint);
        _hint.MouseEvent += (_, mouse) =>
        {
            if (TryHandleHintClick(mouse.Position?.X ?? -1, mouse.Flags))
            {
                mouse.Handled = true;
            }
        };
        Add(_title, _detail, _input, _hint);
    }

    public void Update(PendingToolRequest? request)
    {
        Visible = request is not null;
        if (request is null)
        {
            return;
        }

        // BT-10: risco REAL do Core (ToolRisk.ToString()), não heurística sobre o nome.
        var risk = RiskLabel(request.Risk);

        _title.Text = $" {Cst.TuiText.ApprovalModalTitle}";
        _detail.Text = $" {request.Name}{(risk.Length > 0 ? Cst.TuiText.Separator + risk : string.Empty)}";
        var input = request.Input.Replace("\r", string.Empty).Replace("\n", " ");
        if (input.Length > Cst.TuiLimits.ApprovalInputChars)
        {
            input = input[..Cst.TuiLimits.ApprovalInputChars] + Cst.TuiText.Ellipsis;
        }

        _input.Text = $" {input}";
        _hint.Text = $" {Cst.TuiText.ApprovalModalHint}";
    }

    /// <summary>Traduz o risco real do Core no rótulo exibido (vazio = desconhecido).</summary>
    public static string RiskLabel(string risk) => risk switch
    {
        Cst.TuiRisk.ReadOnly => Cst.TuiText.ApprovalRiskReadOnly,
        Cst.TuiRisk.Write => Cst.TuiText.ApprovalRiskWrite,
        Cst.TuiRisk.Shell => Cst.TuiText.ApprovalRiskShell,
        _ => string.Empty
    };

    /// <summary>Texto da linha de detalhe (nome + risco) — acesso para testes.</summary>
    internal string DetailText => _detail.Text?.ToString() ?? string.Empty;

    /// <summary>Texto da linha de entrada (truncada) — acesso para testes.</summary>
    internal string InputText => _input.Text?.ToString() ?? string.Empty;

    internal bool TryHandleHintClick(int x, MouseFlags flags)
    {
        if (flags != MouseFlags.LeftButtonClicked)
        {
            return false;
        }

        var text = _hint.Text?.ToString() ?? string.Empty;
        var approveIndex = text.IndexOf("[Y]", StringComparison.OrdinalIgnoreCase);
        var denyIndex = text.IndexOf("[N", StringComparison.OrdinalIgnoreCase);
        if (approveIndex >= 0 && x >= approveIndex && x < approveIndex + 3)
        {
            DecisionClicked?.Invoke(this, true);
            return true;
        }

        if (denyIndex >= 0 && x >= denyIndex)
        {
            DecisionClicked?.Invoke(this, false);
            return true;
        }

        return false;
    }
}
