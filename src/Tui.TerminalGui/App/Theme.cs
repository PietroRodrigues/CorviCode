// Tema escuro/TrueColor minimalista da TUI (sem bordas pesadas).
// Origem: paleta COLORS da TUI OpenTUI (src/Tui/src/constants/visual.ts).
// Finalidade: registrar e aplicar os schemes do Terminal.Gui v2 nas views.
using System.Globalization;
using Terminal.Gui.Configuration;
using Terminal.Gui.Drawing;
using Terminal.Gui.ViewBase;
using Attribute = Terminal.Gui.Drawing.Attribute;

namespace CorviCode.Tui.App;

public static class Theme
{
    public const string DarkSchemeName = "corvicode-dark";
    public const string AccentSchemeName = "corvicode-accent";

    public static readonly Color Background = Parse("#0A0A0A");
    public static readonly Color Panel = Parse("#141414");
    public static readonly Color PanelAlt = Parse("#1E1E1E");
    public static readonly Color Text = Parse("#E5E5E5");
    public static readonly Color Muted = Parse("#A3A3A3");
    public static readonly Color Accent = Parse("#F59E0B");
    public static readonly Color Success = Parse("#34D399");
    public static readonly Color Error = Parse("#F87171");

    public static Scheme Dark { get; private set; } = null!;
    public static Scheme AccentScheme { get; private set; } = null!;

    private static bool _registered;

    public static void EnsureRegistered()
    {
        if (_registered)
        {
            return;
        }

        _registered = true;
        Dark = BuildDark();
        AccentScheme = BuildAccent();
        SchemeManager.AddScheme(DarkSchemeName, Dark);
        SchemeManager.AddScheme(AccentSchemeName, AccentScheme);
    }

    public static void Apply(View view) => view.SetScheme(Dark);

    public static void ApplyAccent(View view) => view.SetScheme(AccentScheme);

    private static Color Parse(string hex) => Color.Parse(hex, CultureInfo.InvariantCulture);

    private static Scheme BuildDark() => new()
    {
        Normal = new Attribute(Text, Background),
        HotNormal = new Attribute(Muted, Background),
        Focus = new Attribute(Accent, Background),
        HotFocus = new Attribute(Accent, Background),
        Active = new Attribute(Text, Panel),
        Highlight = new Attribute(Background, Accent),
        Editable = new Attribute(Text, Panel),
        ReadOnly = new Attribute(Muted, Panel),
        Disabled = new Attribute(Muted, Background)
    };

    private static Scheme BuildAccent() => new()
    {
        Normal = new Attribute(Accent, Background),
        HotNormal = new Attribute(Accent, Background),
        Focus = new Attribute(Accent, PanelAlt),
        HotFocus = new Attribute(Accent, PanelAlt),
        Active = new Attribute(Accent, PanelAlt),
        Highlight = new Attribute(Background, Accent),
        Editable = new Attribute(Accent, Panel),
        ReadOnly = new Attribute(Accent, Panel),
        Disabled = new Attribute(Muted, Background)
    };
}