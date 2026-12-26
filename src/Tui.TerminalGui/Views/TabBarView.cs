// Barra de abas da TUI: um rótulo por sessão, ativa destacada.
// Origem: TabBar.tsx da TUI OpenTUI.
// Finalidade: renderizar as abas; a lógica de abas vive em State/SessionTabs.
using CorviCode.Tui.App;
using CorviCode.Tui.State;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;

namespace CorviCode.Tui.Views;

public sealed class TabBarView : View
{
    private const int TabWidth = 18;
    private SessionTabsState _tabs = SessionTabsState.Empty;

    public void SetTabs(SessionTabsState tabs)
    {
        _tabs = tabs;
        Rebuild();
    }

    private void Rebuild()
    {
        RemoveAll();

        var column = 0;
        var index = 0;
        foreach (var sessionId in _tabs.Tabs)
        {
            var label = SessionTabs.ShortSessionId(_tabs.LabelOf(sessionId) ?? sessionId);
            var tab = new Label
            {
                Text = $" {index + 1}·{label} ",
                X = Pos.Absolute(column),
                Y = Pos.Absolute(0),
                Width = Dim.Absolute(TabWidth),
                Height = Dim.Absolute(1)
            };

            if (sessionId == _tabs.ActiveId)
            {
                Theme.ApplyAccent(tab);
            }
            else
            {
                Theme.Apply(tab);
            }

            Add(tab);
            column += TabWidth;
            index++;
        }
    }
}