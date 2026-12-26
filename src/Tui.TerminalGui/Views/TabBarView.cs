// Barra de abas da TUI: um rótulo por sessão, ativa destacada.
// Origem: TabBar.tsx da TUI OpenTUI.
// Finalidade: renderizar as abas; a lógica de abas vive em State/SessionTabs.
using CorviCode.Tui.App;
using CorviCode.Tui.State;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;
using Cst = Contracts.Constants.Constants;

namespace CorviCode.Tui.Views;

public sealed class TabBarView : View
{
    private SessionTabsState _tabs = SessionTabsState.Empty;

    public TabBarView()
    {
        CanFocus = false;
        Theme.Apply(this);
    }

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
            // Título quase completo: só corta no teto largo da barra, nunca
            // no truncamento curto de 8 caracteres do rótulo curto.
            var label = SessionTabs.ShortSessionId(
                _tabs.LabelOf(sessionId) ?? sessionId,
                Cst.TuiLimits.TabTitleChars);
            var text = $" {index + 1}·{label} ";

            // Largura dinâmica: cada aba ocupa exatamente o seu texto (com o
            // TabWidth como piso), evitando truncar cedo e desperdiçar linha.
            var width = Math.Max(Cst.TuiLimits.TabWidth, text.Length);
            var tab = new Label
            {
                Text = text,
                X = Pos.Absolute(column),
                Y = Pos.Absolute(0),
                Width = Dim.Absolute(width),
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
            column += width;
            index++;
        }
    }
}