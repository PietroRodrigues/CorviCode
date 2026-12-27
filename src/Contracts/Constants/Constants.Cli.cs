// Fonte única de literais da interface de linha de comando (CLI).
// Origem: módulo src/Cli (programa corvi).
// Finalidade: centralizar flags, ajuda, prompts, mensagens e rótulos exibidos
// no terminal, espelhando a regra de centralização dos demais domínios.
namespace Contracts.Constants;

public static partial class Constants
{
    public static class Cli
    {
        // ----- Identidade e flags -----
        public const string AppName = "corvi";
        public const string HelpFlag = "-h";
        public const string HelpFlagLong = "--help";
        public const string HelpFlagShort = "-?";
        public const string SettingsFlag = "-s";
        public const string SettingsFlagLong = "--settings";
        public const string MigrateFlag = "--migrate";
        public const string MiniFlag = "--mini";
        public const string ModelFlag = "-m";
        public const string ModelFlagLong = "--model";

        /// <summary>Aviso quando não há terminal interativo e a TUI não pode abrir (regra D1 sem TTY).</summary>
        public const string MiniFallbackNotice =
            "terminal não interativo detectado: usando o REPL (--mini). Abra em um terminal interativo para usar a TUI.";

        /// <summary>Valor especial de -m que lista os modelos em vez de definir um.</summary>
        public const string ModelListKeyword = "list";

        // ----- Erros de uso -----
        public const string UsageErrorTitle = "erro de uso:";
        public const string UsageHint = "use -h para ver a ajuda.";
        public const string MissingModelValue =
            "a opção -m exige um nome de modelo (ou 'list' para listar os modelos).";
        public const string UnknownArgumentTemplate = "argumento desconhecido: {0}.";
        public const string ConflictingActions =
            "combine apenas uma ação por execução (-s, -m list, --migrate ou -h); --mini é modificador.";

        // ----- Ajuda -----
        public const string HelpText = """
            corvi — assistente local de IA no terminal

            Uso:
              corvi                 abre a TUI (interface rica)
              corvi --mini          abre o REPL de texto (CLI)
              corvi -m <modelo>     inicia com o modelo escolhido (TUI ou --mini)
              corvi -m list         lista os modelos instalados
              corvi -s              mostra a configuração resolvida
              corvi --migrate       executa as migrações SQLite e encerra
              corvi -h              mostra esta ajuda

            No REPL (--mini):
              /model                lista os modelos
              /model <nome|número>  troca o modelo ativo
              /clear                limpa o contexto da conversa
              /help                 mostra estes comandos
              /sair                 encerra (Ctrl+C também sai quando ocioso)

            Nota: sem terminal interativo (pipe/CI), corvi usa o REPL automaticamente.
            """;

        // ----- REPL -----
        public const string ReplPrompt = "você> ";
        public const string BannerTemplate =
            "{0} — modelo {1} · workspace {2}\ndigite uma mensagem; /help mostra os comandos.";

        /// <summary>Rótulo da mensagem do assistente, com o nome do modelo ativo.</summary>
        public const string AssistantLabelTemplate = "{0} ({1}): ";

        /// <summary>Indicador de geração: "pensando" + quadro animado de pontos.</summary>
        public const string ThinkingTemplate = "pensando{0}";
        public static readonly string[] ThinkingFrames = [".", "..", "..."];
        public const int ThinkingIntervalMs = 350;
        public static readonly int ThinkingMaxLength = ThinkingTemplate.Length + ThinkingFrames[^1].Length;
        public const string Farewell = "até logo!";
        public const string TurnCancelled = "turno cancelado.";
        public const string SlashHelpText =
            "/model lista os modelos · /model <nome|número> troca o modelo · " +
            "/clear limpa o contexto · /sair encerra";
        public const string UnknownSlashTemplate = "comando desconhecido: {0}. Digite /help.";
        public const string ContextCleared = "contexto limpo.";
        public const string SlashSair = "/sair";
        public const string SlashExit = "/exit";
        public const string SlashHelp = "/help";
        public const string SlashModel = "/model";
        public const string SlashClear = "/clear";

        // ----- Modelos -----
        public const string ModelListHeader = "modelos instalados:";
        public const string ModelListEmpty =
            "nenhum modelo baixado. Baixe um com: ollama pull <modelo>.";
        public const string ModelListErrorTemplate = "não foi possível consultar os modelos: {0}";
        public const string ModelRowTemplate = "  {0,2}. {1}";
        public const string ModelActiveSuffix = " (ativo)";
        public const string ModelSwitchedTemplate = "modelo ativo: {0}";
        public const string ModelNotFoundTemplate = "modelo '{0}' não está instalado no servidor.";
        public const string ModelIndexOutOfRangeTemplate =
            "posição fora da última lista (1-{0}). Rode /model para recarregar.";
        public const string RunModelFirst = "rode /model primeiro para carregar a lista.";
        public const double BytesPerGigabyte = 1_000_000_000d;
        public const string GigabyteSuffix = "GB";
        public const string DetailSeparator = " · ";
        public const string EmDash = " — ";

        // ----- Configuração -----
        public const string SettingsTitle = "configuração resolvida:";
        public const string SettingsRowTemplate = "  {0}: {1}";
        public const string SettingsWorkspace = "workspace";
        public const string SettingsModel = "modelo";
        public const string SettingsServer = "servidor";
        public const string SettingsSessions = "sessões";
        public const string SettingsLog = "log";
        public const string SettingsShell = "shell";
        public const string SettingsShellOn = "habilitado";
        public const string SettingsShellOff = "desabilitado";
        public const string SettingsUnknown = "desconhecido";

        // ----- Migrações -----
        public const string MigrationsRunning = "executando migrações...";
        public const string MigrationsCompleted = "migrações concluídas.";
        public const string MigrationsFailedTemplate = "migração falhou: {0}";

        // ----- Ferramentas / aprovação -----
        public const int ApprovalInputChars = 160;
        public const string TruncationSuffix = "…";
        public const string ApprovalPromptTemplate = """
              permitir a ferramenta {0} ({1})?
              entrada: {2}
              [Y] aprovar  [N/Esc] negar: 
            """;
        public const string ApprovalAccepted = "aprovada.";
        public const string ApprovalDenied = "negada.";
        public const string ToolRunningTemplate = "· ferramenta: {0}";
        public const string ToolOkMarker = "+";
        public const string ToolFailMarker = "x";
        public const string ToolResultTemplate = "{0} {1}";
        public const string RiskReadOnlyName = "ReadOnly";
        public const string RiskWriteName = "Write";
        public const string RiskShellName = "Shell";
        public const string RiskReadOnly = "somente leitura";
        public const string RiskWrite = "escrita";
        public const string RiskShell = "comando";
        public const string RiskUnknown = "desconhecido";

        // ----- Erros gerais -----
        public const string ErrorLineTemplate = "erro [{0}]: {1}";
        public const string GenericFailureTemplate = "falha: {0}";
        public const string ServerUnavailableMessage =
            "o servidor local não está respondendo; inicie o Ollama e tente novamente.";
    }
}