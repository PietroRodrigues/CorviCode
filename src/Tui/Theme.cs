// Tema escuro minimalista da TUI (sem bordas pesadas) — tarefa RNF-05.
// Origem: paleta COLORS da TUI OpenTUI (src/Tui/src/constants/visual.ts),
// reduzida à paleta de 16 cores do terminal; port de
// git show a6574da:src/Tui.TerminalGui/App/Theme.cs.
// Finalidade: registrar e aplicar os schemes do Terminal.Gui v2 nas views.
//
// Por que 16 cores e não truecolor (#RRGGBB):
// - Em terminais/drivers sem truecolor o Terminal.Gui v2 descarta o atributo
//   colorido e a célula fica sem cor (Cell.Attribute nulo): o fundo "vaza" e
//   o fundo do terminal aparece por trás de Window/Chat/Input/Status.
// - As 16 cores básicas são aceitas tanto pela saída ANSI (SGR 3x/4x/9x)
//   quanto pela API de console do Windows, então o preenchimento sólido é
//   garantido em qualquer terminal.
// - O scheme "Base" embutido do v2 usa cores None (transparente) de propósito;
//   por isso cada view recebe um scheme explícito com fundo sólido.
using Terminal.Gui.Configuration;
using Terminal.Gui.Drawing;
using Terminal.Gui.ViewBase;
using Attribute = Terminal.Gui.Drawing.Attribute;

namespace CorviCode.Tui;

public static class Theme
{
    public const string DarkSchemeName = "corvicode-dark";
    public const string AccentSchemeName = "corvicode-accent";

    // Paleta 16 cores (compatível com qualquer driver/terminal).
    // Black é o único fundo escuro sólido da paleta; Painel/Chat/Input/Status
    // compartilham o fundo e se distinguem por cor de texto e destaques.
    public static readonly Color Background = Color.Black;
    public static readonly Color Panel = Color.Black;
    public static readonly Color PanelAlt = Color.DarkGray;
    public static readonly Color Text = Color.White;
    public static readonly Color Muted = Color.Gray;
    public static readonly Color Accent = Color.Yellow;
    // Decisão do product owner (2026-12-28): success = azul claro neon
    // (BrightCyan, ANSI 96 — não o Cyan padrão, que é ANSI 36). O verde foi
    // removido da paleta; o contrato §3.1 do docs/BacklogTUI.md foi atualizado
    // para oficializar o cyan como cor de sucesso.
    public static readonly Color Success = Color.BrightCyan;
    public static readonly Color Error = Color.Red;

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

    /// <summary>Aplica o scheme escuro (fundo sólido) à view e seus papéis.</summary>
    public static void Apply(View view) => view.SetScheme(Dark);

    /// <summary>Aplica o scheme de destaque (aba ativa, seleção de menu, prompt).</summary>
    public static void ApplyAccent(View view) => view.SetScheme(AccentScheme);

    private static Scheme BuildDark() => new()
    {
        Normal = new Attribute(Text, Background),
        HotNormal = new Attribute(Muted, Background),
        Focus = new Attribute(Accent, Background),
        HotFocus = new Attribute(Accent, Background),
        Active = new Attribute(Text, Panel),
        HotActive = new Attribute(Text, Panel),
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
        HotActive = new Attribute(Accent, PanelAlt),
        Highlight = new Attribute(Background, Accent),
        Editable = new Attribute(Accent, Panel),
        ReadOnly = new Attribute(Accent, Panel),
        Disabled = new Attribute(Muted, Background)
    };
}