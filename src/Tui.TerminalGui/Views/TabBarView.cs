using CorviCode.Tui.App;
using CorviCode.Tui.State;
using Terminal.Gui.Input;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;
using Cst = Contracts.Constants.Constants;

namespace CorviCode.Tui.Views;

public sealed class TabBarView : View
{
    private SessionTabsState _tabs = SessionTabsState.Empty;

    public event EventHandler<int>? TabClicked;
    public event EventHandler<int>? TabCloseClicked;
    public event EventHandler? NewTabClicked;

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
        for (var index = 0; index < _tabs.Tabs.Count; index++)
        {
            var sessionId = _tabs.Tabs[index];
            var label = SessionTabs.ShortSessionId(
                _tabs.LabelOf(sessionId) ?? sessionId,
                Cst.TuiLimits.TabTitleChars);
            var closeSuffix = $" {Cst.TuiText.TabClose} ";
            var text = $" {index + 1}·{label}{closeSuffix}";

            var width = Math.Max(Cst.TuiLimits.TabWidth, text.Length);
            var tabIndex = index;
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

            tab.MouseEvent += (_, mouse) =>
            {
                if (TryHandleTabClick(tabIndex, text, closeSuffix, mouse.Position?.X ?? -1, mouse.Flags))
                {
                    mouse.Handled = true;
                }
            };

            Add(tab);
            column += width;
        }

        AddNewTabButton(column);
    }

    private void AddNewTabButton(int column)
    {
        var text = $" {Cst.TuiText.TabNew} ";
        var button = new Label
        {
            Text = text,
            X = Pos.Absolute(column),
            Y = Pos.Absolute(0),
            Width = Dim.Absolute(Math.Max(Cst.TuiLimits.TabNewButtonWidth, text.Length)),
            Height = Dim.Absolute(1)
        };
        Theme.Apply(button);
        button.MouseEvent += (_, mouse) =>
        {
            if (TryHandleNewTabClick(mouse.Flags))
            {
                mouse.Handled = true;
            }
        };
        Add(button);
    }

    internal bool TryHandleNewTabClick(MouseFlags flags)
    {
        if (flags != MouseFlags.LeftButtonClicked)
        {
            return false;
        }

        NewTabClicked?.Invoke(this, EventArgs.Empty);
        return true;
    }

    internal bool TryHandleTabClick(int tabIndex, string text, string closeSuffix, int x, MouseFlags flags)
    {
        if (flags != MouseFlags.LeftButtonClicked)
        {
            return false;
        }

        var closeStart = Math.Max(0, text.Length - closeSuffix.Length);
        if (x >= closeStart)
        {
            TabCloseClicked?.Invoke(this, tabIndex);
        }
        else
        {
            TabClicked?.Invoke(this, tabIndex);
        }

        return true;
    }
}
