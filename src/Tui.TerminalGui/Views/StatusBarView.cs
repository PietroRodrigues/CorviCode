// Rodapé: aba ativa, contexto, modelo, agente e status da sessão.
// Origem: StatusBar.tsx da TUI OpenTUI.
// Finalidade: linha única de status; dados vêm de SessionState.
using CorviCode.Tui.App;
using CorviCode.Tui.State;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;
using Cst = Contracts.Constants.Constants;

namespace CorviCode.Tui.Views;

public sealed class StatusBarView : View
{
    private readonly Label _label = new()
    {
        X = Pos.Absolute(0),
        Y = Pos.Absolute(0),
        Width = Dim.Fill(),
        Height = Dim.Absolute(1)
    };

    public StatusBarView()
    {
        CanFocus = false;
        Theme.Apply(this);
        Theme.Apply(_label);
        Add(_label);
    }

    public void Update(SessionState state, string activeTabLabel)
    {
        var text = string.Format(
            Cst.TuiText.StatusTemplate,
            activeTabLabel,
            state.Context.Percent,
            state.Session.Model,
            state.Session.Agent,
            state.Status);

        if (state.PendingToolRequest is { RequiresDecision: true } pending)
        {
            text += string.Format(Cst.TuiText.ApprovalHintTemplate, pending.Name);
        }

        _label.Text = text;
    }
}