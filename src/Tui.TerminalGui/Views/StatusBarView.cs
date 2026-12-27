// Rodapé: sessão/contexto + atalhos (2 linhas).
// Origem: StatusBar.tsx da TUI OpenTUI.
// Finalidade: status compacto; dados vêm de SessionState.
using CorviCode.Tui.App;
using CorviCode.Tui.State;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;
using Cst = Contracts.Constants.Constants;

namespace CorviCode.Tui.Views;

public sealed class StatusBarView : View
{
    private readonly Label _contextLine = new()
    {
        X = Pos.Absolute(0),
        Y = Pos.Absolute(0),
        Width = Dim.Fill(),
        Height = Dim.Absolute(1)
    };

    private readonly Label _shortcutsLine = new()
    {
        X = Pos.Absolute(0),
        Y = Pos.Absolute(1),
        Width = Dim.Fill(),
        Height = Dim.Absolute(1)
    };

    public StatusBarView()
    {
        CanFocus = false;
        Theme.Apply(this);
        Theme.Apply(_contextLine);
        Theme.Apply(_shortcutsLine);
        _shortcutsLine.Text = Cst.TuiText.StatusShortcuts;
        Add(_contextLine, _shortcutsLine);
    }

    public void Update(SessionState state, string activeTabLabel)
    {
        var session = !string.IsNullOrWhiteSpace(activeTabLabel)
            ? activeTabLabel
            : (!string.IsNullOrWhiteSpace(state.Session.Cwd) && state.Session.Cwd != Cst.TuiText.Ellipsis
                ? state.Session.Cwd
                : state.Session.SessionId);

        var text = string.Format(Cst.TuiText.StatusContextTemplate, session, state.Context.Percent);
        if (state.PendingToolRequest is { RequiresDecision: true } pending)
        {
            text += string.Format(Cst.TuiText.ApprovalHintTemplate, pending.Name);
        }

        _contextLine.Text = text;
    }
}
