// Painel compacto de aprovação de ferramenta (ApprovalModal da TUI OpenTUI).
// Finalidade: exibir nome, risco, entrada e dica Y/N sem roubar foco do prompt.
using CorviCode.Tui.App;
using CorviCode.Tui.State;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;
using Cst = Contracts.Constants.Constants;

namespace CorviCode.Tui.Views;

public sealed class ApprovalView : View
{
    public const int PanelHeight = 4;

    private readonly Label _title = new()
    {
        X = Pos.Absolute(1),
        Y = Pos.Absolute(0),
        Width = Dim.Fill(),
        Height = Dim.Absolute(1)
    };

    private readonly Label _detail = new()
    {
        X = Pos.Absolute(1),
        Y = Pos.Absolute(1),
        Width = Dim.Fill(),
        Height = Dim.Absolute(1)
    };

    private readonly Label _input = new()
    {
        X = Pos.Absolute(1),
        Y = Pos.Absolute(2),
        Width = Dim.Fill(),
        Height = Dim.Absolute(1)
    };

    private readonly Label _hint = new()
    {
        X = Pos.Absolute(1),
        Y = Pos.Absolute(3),
        Width = Dim.Fill(),
        Height = Dim.Absolute(1)
    };

    public ApprovalView()
    {
        CanFocus = false;
        Visible = false;
        Theme.Apply(this);
        Theme.ApplyAccent(_title);
        Theme.Apply(_detail);
        Theme.Apply(_input);
        Theme.ApplyAccent(_hint);
        Add(_title, _detail, _input, _hint);
    }

    public void Update(PendingToolRequest? request)
    {
        Visible = request is not null;
        if (request is null)
        {
            return;
        }

        var risk = request.Name switch
        {
            var name when name.Contains("read", StringComparison.OrdinalIgnoreCase) =>
                Cst.TuiText.ApprovalRiskReadOnly,
            var name when name.Contains("write", StringComparison.OrdinalIgnoreCase) ||
                          name.Contains("edit", StringComparison.OrdinalIgnoreCase) =>
                Cst.TuiText.ApprovalRiskWrite,
            var name when name.Contains("shell", StringComparison.OrdinalIgnoreCase) ||
                          name.Contains("bash", StringComparison.OrdinalIgnoreCase) =>
                Cst.TuiText.ApprovalRiskShell,
            _ => string.Empty
        };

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
}
