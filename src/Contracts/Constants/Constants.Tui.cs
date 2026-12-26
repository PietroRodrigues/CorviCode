// Parte da fonte única de literais da TUI .NET (Terminal.Gui v2).
// Origem: textos de interface da TUI migrada de OpenTUI.
// Finalidade: centralizar rótulos/status/mensagens exibidos pela TUI.
namespace Contracts.Constants;

public static partial class Constants
{
    /// <summary>Rótulos de papel exibidos no chat da TUI.</summary>
    public static class TuiRoles
    {
        public const string User = "você";
        public const string Assistant = "corvicode";
        public const string System = "sistema";
        public const string Thought = "pensamento";
        public const string ToolFallback = "ferramenta";
    }

    /// <summary>Status da sessão exibidos no rodapé e no chat.</summary>
    public static class TuiStatus
    {
        public const string Connecting = "conectando…";
        public const string Thinking = "pensando…";
        public const string Ready = "pronto";
        public const string Error = "erro";
        public const string Cancelled = "cancelado";
        public const string CancelledMarker = "[cancelado]";
    }

    /// <summary>Mensagens e placeholders da TUI.</summary>
    public static class TuiText
    {
        public const string Ellipsis = "…";
        public const string StreamingSuffix = "…";
        public const string NewSessionLabel = "New session";
        public const string MenuTitle = "CorviCode · Menu";
        public const string MenuNoMatches = "Nenhum item corresponde ao filtro.";
        public const string MenuFooter = "↑↓ navegar · Enter abrir · Esc fechar";
        public const string BackendNotComposed =
            "Backend ainda não composto nesta fase da migração (Terminal.Gui v2).";
        public const string DisconnectedModel = "(desconectado)";
        public const string TurnErrorTemplate = "Erro no turno: {0}";
        public const string StatusTemplate =
            " {0} · ctx {1}% · {2} · {3} · {4} ";
    }

    /// <summary>Limites de apresentação da TUI.</summary>
    public static class TuiLimits
    {
        public const int ContextWindowTokens = 32768;
        public const int TabWidth = 18;
        public const int SessionTabLabelChars = 8;
        public const int MenuLabelColumn = 58;
        public const int MenuMaxItemRows = 10;
        public const int MenuHeaderLines = 2;
        public const int DraftTitleChars = 48;
    }
}