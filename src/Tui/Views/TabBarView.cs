// Barra de abas da TUI (RF-10): abas auto-desenhadas (mesmo padrão de
// ChatView) com contorno sutil, botão de fechar com cor de fundo e largura
// uniforme dinâmica — todas as abas iguais; o título que não cabe é
// truncado com "…" no final (FIX_TUI: separação visual + tamanho estável).
// Layout de cada aba: [│ prefixo+título… x│] seguido do botão de nova aba.
using CorviCode.Tui.State;
using Terminal.Gui.Drivers;
using Terminal.Gui.Drawing;
using Terminal.Gui.Input;
using Terminal.Gui.ViewBase;
using Cst = Contracts.Constants.Constants;
using Attribute = Terminal.Gui.Drawing.Attribute;

namespace CorviCode.Tui.Views;

public sealed class TabBarView : View
{
    // Geometria da aba: borda esquerda (1) + interior + borda direita (1);
    // o interior reserva a zona de fechar " x " (3 células) logo antes da
    // borda direita. Largura mínima comporta bordas + fechar + " n·" + 1 char.
    private const int CloseZoneChars = 3;
    private const int BorderChars = 2;
    private const int MinSlotWidth = 9;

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

    private void Rebuild() => SetNeedsDraw();

    // ---------------------------------------------------------------- layout

    /// <summary>Uma aba no layout: posição, largura uniforme, conteúdo e estado.</summary>
    internal sealed record TabSlot(
        int Index,
        int X,
        int Width,
        string Prefix,
        string Label,
        bool Active);

    /// <summary>Layout puro (testável sem driver): abas uniformes + botão nova aba.</summary>
    internal sealed record TabLayout(
        IReadOnlyList<TabSlot> Slots,
        int NewButtonX,
        int TabsWidth);

    /// <summary>
    /// Calcula o layout para a largura disponível: largura uniforme para todas
    /// as abas, dinâmica ao conteúdo (maior título) e ao viewport (reduz para
    /// caber); títulos que não cabem são truncados com "…".
    /// </summary>
    internal TabLayout ComputeLayout(int availableWidth)
    {
        var count = _tabs.Tabs.Count;
        if (count == 0)
        {
            return new TabLayout([], 0, 0);
        }

        var newButtonWidth = Cst.TuiLimits.TabNewButtonWidth;
        var prefixes = new string[count];
        var labels = new string[count];
        var maxNeeded = MinSlotWidth;

        for (var index = 0; index < count; index++)
        {
            var sessionId = _tabs.Tabs[index];
            var label = SessionTabs.ShortSessionId(
                _tabs.LabelOf(sessionId) ?? sessionId,
                Cst.TuiLimits.TabTitleChars);
            prefixes[index] = $" {index + 1}·";
            labels[index] = label;
            maxNeeded = Math.Max(
                maxNeeded,
                BorderChars + CloseZoneChars + prefixes[index].Length + label.Length);
        }

        // Dinâmico: cabe o maior título, reduz para caber no viewport
        // (reservando o botão de nova aba) e nunca abaixo do mínimo.
        var budget = availableWidth - newButtonWidth;
        var slot = budget > 0 ? Math.Min(maxNeeded, budget / count) : maxNeeded;
        slot = Math.Max(slot, MinSlotWidth);

        var slots = new List<TabSlot>(count);
        var column = 0;
        for (var index = 0; index < count; index++)
        {
            var labelLimit = slot - BorderChars - CloseZoneChars - prefixes[index].Length;
            slots.Add(new TabSlot(
                index,
                column,
                slot,
                prefixes[index],
                TruncateLabel(labels[index], Math.Max(0, labelLimit)),
                _tabs.Tabs[index] == _tabs.ActiveId));
            column += slot;
        }

        return new TabLayout(slots, column, column);
    }

    private static string TruncateLabel(string label, int limit)
    {
        if (limit <= 0)
        {
            return string.Empty;
        }

        if (label.Length <= limit)
        {
            return label;
        }

        return limit == 1
            ? Cst.TuiText.Ellipsis
            : string.Concat(label[..(limit - 1)], Cst.TuiText.Ellipsis);
    }

    // --------------------------------------------------------------- desenho

    protected override bool OnDrawingContent(DrawContext? context)
    {
        var driver = GetDriver();
        if (driver is null)
        {
            return true;
        }

        var width = Viewport.Width;
        var height = Viewport.Height;
        var layout = ComputeLayout(width);

        // Fundo sólido em toda a barra: apaga resíduo de abas mais largas de
        // renders anteriores (SetTabs com menos/menores abas).
        driver.SetAttribute(new Attribute(Theme.Text, Theme.Background));
        for (var row = 0; row < height; row++)
        {
            driver.Move(Frame.X, Frame.Y + row);
            driver.AddStr(new string(' ', Math.Max(0, width)));
        }

        if (height > 0)
        {
            var top = Frame.Y;
            foreach (var slot in layout.Slots)
            {
                DrawTab(driver, slot, top);
            }

            DrawNewTabButton(driver, layout.NewButtonX, top);
        }

        context?.AddDrawnRectangle(Viewport);
        return true;
    }

    private void DrawTab(IDriver driver, TabSlot slot, int y)
    {
        var x = Frame.X + slot.X;
        var width = slot.Width;

        // Contorno sutil: muted na aba inativa, accent na ativa.
        var border = slot.Active
            ? new Attribute(Theme.Accent, Theme.Background)
            : new Attribute(Theme.Muted, Theme.Background);
        var label = slot.Active
            ? new Attribute(Theme.Accent, Theme.Background)
            : new Attribute(Theme.Text, Theme.Background);

        // Botão de fechar com cor de fundo (accent invertido na aba ativa;
        // painel cinza nas demais) — mais fácil de localizar.
        var close = slot.Active
            ? new Attribute(Theme.Background, Theme.Accent)
            : new Attribute(Theme.Text, Theme.PanelAlt);

        driver.SetAttribute(border);
        driver.Move(x, y);
        driver.AddStr(Cst.TuiText.TabBorder);

        driver.SetAttribute(label);
        driver.Move(x + 1, y);
        driver.AddStr(string.Concat(slot.Prefix, slot.Label)
            .PadRight(width - BorderChars - CloseZoneChars));

        driver.SetAttribute(close);
        driver.Move(x + width - CloseZoneChars - 1, y);
        driver.AddStr($" {Cst.TuiText.TabClose} ");

        driver.SetAttribute(border);
        driver.Move(x + width - 1, y);
        driver.AddStr(Cst.TuiText.TabBorder);
    }

    private void DrawNewTabButton(IDriver driver, int x, int y)
    {
        driver.SetAttribute(new Attribute(Theme.Text, Theme.Background));
        driver.Move(Frame.X + x, y);
        driver.AddStr($" {Cst.TuiText.TabNew} ".PadRight(Cst.TuiLimits.TabNewButtonWidth));
    }

    // ----------------------------------------------------------------- mouse

    protected override bool OnMouseEvent(Mouse mouse)
    {
        if (mouse.Flags == MouseFlags.LeftButtonClicked)
        {
            var x = mouse.Position?.X ?? -1;
            if (TryHandleClickAt(x))
            {
                mouse.Handled = true;
                return true;
            }
        }

        return base.OnMouseEvent(mouse);
    }

    private bool TryHandleClickAt(int x)
    {
        if (x < 0)
        {
            return false;
        }

        var layout = ComputeLayout(Viewport.Width);

        foreach (var slot in layout.Slots)
        {
            if (x >= slot.X && x < slot.X + slot.Width)
            {
                return TryHandleTabClick(
                    slot.Index, slot.Width, x - slot.X, MouseFlags.LeftButtonClicked);
            }
        }

        if (x >= layout.NewButtonX && x < layout.NewButtonX + Cst.TuiLimits.TabNewButtonWidth)
        {
            return TryHandleNewTabClick(MouseFlags.LeftButtonClicked);
        }

        return false;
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

    /// <summary>
    /// Lógica pura do clique na aba (testável sem driver): largura uniforme —
    /// a zona de fechar é o " x " final do interior (últimas 3 células antes
    /// da borda direita); a borda direita conta como clique no corpo.
    /// </summary>
    internal bool TryHandleTabClick(int tabIndex, int tabWidth, int x, MouseFlags flags)
    {
        if (flags != MouseFlags.LeftButtonClicked)
        {
            return false;
        }

        var closeStart = tabWidth - CloseZoneChars - 1;
        if (x >= closeStart && x < tabWidth - 1)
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