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
        public const string Cancelling = "cancelando…";
        public const string LoadingSession = "carregando sessão…";
        public const string ContextCleared = "contexto limpo";
        public const string Approval = "aprovação";
        public const string ApprovalRegistered = "aprovação registrada";
        public const string Tool = "ferramenta";
        public const string ToolDone = "concluída";
        public const string ToolFailed = "falhou";
        public const string CancelledMarker = "[cancelado]";
    }

    /// <summary>Mensagens e placeholders da TUI.</summary>
    public static class TuiText
    {
        public const string Ellipsis = "…";
        public const string StreamingSuffix = " ▌";
        public const string NewSessionLabel = "New session";
        public const string MenuTitle = "CorviCode · Menu";
        public const string SearchLabel = "Search ";
        public const string SearchPlaceholder = "digite no campo abaixo...";
        public const string MenuNoMatches = "Nenhum item corresponde ao filtro.";
        public const string MenuFooter = "↑↓ navegar · ← voltar · → confirmar · Enter abrir · Esc fechar";
        public const string PickerFooter = "↑↓ navegar · Enter selecionar · Esc voltar · filtro no campo";
        public const string StatusTemplate =
            " {0} · ctx {1}% · {2} · {3} · {4} ";

        public const string Separator = " · ";
        public const string Space = " ";
        public const string Slash = "/";
        public const string NewLine = "\n";

        /// <summary>Barra de destaque à esquerda do campo de prompt (fallback ASCII para cmd/Windows Terminal).</summary>
        public const string InputPrompt = ">";
        public const string InputPlaceholder = "Digite sua mensagem...";
        public const string InputHintTemplate = "{0} · {1} · {2}";
        public const string UserBar = ">";
        public const string ThinBar = "|";
        public const string ToolMarkerOk = "+";
        public const string ToolMarkerError = "x";
        public const string ToolMarkerNeutral = "*";
        public const string SelectedMarker = ">";
        public const string ActiveMarker = "*";
        public const string TabClose = "x";
        public const string TabNew = "+";

        // Contorno sutil das abas (barra superior): separa visualmente uma
        // aba da outra sem borda pesada (RNF-05: tema minimalista).
        public const string TabBorder = "│";
        public const string ChatEmptyTitle = "CorviCode";
        public const string ChatEmptySubtitle =
            "Assistente local · Ollama · digite abaixo para começar";
        public const string JumpLatest = "Ir para o fim";
        public const string ThinkingPrefix = "pensando";
        public const string ErrorTemplate = "erro: {0} · {1}";
        public const string NoTurnRunning = "Use /sair para encerrar";
        public const string TurnCancelled = "Turno cancelado";
        public const string CopiedTemplate = "ID da sessão copiado: {0}";
        public const string CopiedSelection = "Seleção copiada";
        public const string CopyFailed = "Não foi possível copiar";
        public const string PasteFailed = "Não foi possível colar do clipboard.";
        public const string ClipboardUnavailable = "Clipboard indisponível neste terminal.";
        public const string MetricsUnit = "tok/s";
        public const string MillisecondsUnit = "ms";
        public const string SecondsUnit = "s";
        public const string FallbackAgent = "agente";
        public const string FallbackModel = "modelo";
        public const string ModelCommand = "/model";
        public const string ModelCommandHint =
            "Rode /model antes de usar um índice, ou informe o nome exato do modelo.";
        public const string ModelIndexOutOfRange =
            "Índice fora da última lista de /model; rode /model para atualizar ou informe o nome exato.";
        public const string ModelNotFound = "Modelo nao encontrado no Ollama.";
        public const string ModelActiveNoticeTemplate = "Modelo ativo: {0}";
        public const string ModelLoading = "Consultando /api/tags no Ollama...";

        // Seleção de modelos dentro do menu integrado (FIX_TUI_MENU §6).
        public const string ModelsLoading = "Carregando modelos...";
        public const string ModelsEmpty = "Nenhum modelo encontrado";

        // Funcionalidades ainda sem integração real (FIX_TUI_MENU §7):
        // identificação clara em vez de simular operações inexistentes.
        public const string ComingSoonTitle = "Em breve";
        public const string ComingSoonMessage =
            "Esta funcionalidade estará disponível futuramente.";
        public const string ModelPickerFooter =
            "/model <nome|indice> · ↑↓ escolher · Enter trocar · Esc fechar";
        public const string StatusContextTemplate = "{0} · Contexto: {1}%";
        public const string StatusShortcuts = "Ctrl+C copiar/cancelar · Ctrl+V colar · Ctrl+T/W abas · Ctrl+O abrir · Ctrl+Y ID · Ctrl+L limpar · /sair encerrar";
        public const string NoSavedSessions = "Nenhuma sessão salva corresponde ao filtro.";
        public const string SessionLoadFailed = "Nao foi possivel carregar o historico da sessao.";
        public const string SessionPickerTitle = "Abrir sessão";
        public const string ModelPickerTitle = "Modelos instalados no Ollama";
        public const string ModelPickerEmpty =
            "Nenhum modelo baixado. Rode: ollama pull qwen2.5:3b";
        public const string ModelPickerUnavailable =
            "Ollama offline ou indisponivel. O modelo ativo foi mantido.";
        public const string InfoTitle = "Informação";
        public const string ApprovalModalTitle = "Permitir esta ferramenta?";
        public const string ApprovalModalHint = "[Y] aprovar   [N/Esc] negar";
        public const string ApprovalRiskReadOnly = "somente leitura";
        public const string ApprovalRiskWrite = "escrita";
        public const string ApprovalRiskShell = "comando";

        // Rótulo de ambiente do StatusBar (BT-07): cwd · git: <branch> · ADM.
        public const string AdminLabel = "ADM";
        public const string UserLabel = "Usuário padrão";
        public const string GitBranchLabel = "git: ";

        // Ajuda dos comandos slash da TUI (RF-07). Os nomes dos comandos
        // (/sair, /exit, /clear, /help) são o contrato compartilhado com a
        // CLI: vivem em Constants.Cli (SlashSair/SlashExit/SlashClear/
        // SlashHelp) e são reaproveitados pela TUI para não duplicar literais.
        public const string SlashHelpText =
            "/clear limpa o contexto · /sair encerra";

        // Erro interno da frente TUI (OnError): exceções do loop principal
        // precisam ficar visíveis — o console é dono da TUI e o stack trace
        // não pode ir para Console.Error (corromperia a tela).
        public const string InternalErrorTemplate = "erro interno: {0}";

        // Renomear sessão (BT-05c): fluxo "menu pede o próximo texto".
        public const string RenamePromptNotice =
            "digite o novo título da sessão";
        public const string SessionRenamedTemplate = "sessão renomeada: {0}";
        public const string SessionNotFoundForRenameTemplate =
            "Sessão '{0}' não encontrada para renomear.";
        public const string ApprovalHintTemplate = " · {0} aguardando aprovação (Y/N) ";

        public const string ModelParamInfoTemplate = "num_ctx: {0} · modelo padrão: {1}";
        public const string DefaultModelInfoTemplate = "Modelo padrão configurado: {0}";
        public const string ProviderStatusTemplate = "Provedor local: {0}";
        public const string EndpointInfoTemplate = "Endpoint: {0}";
        public const string PullInfo = "Baixe novos modelos pelo terminal do provedor local.";
        public const string SubagentsInfo =
            "Subagentes: Leitor (reader), Escritor (writer) e Revisor (reviewer).";
        public const string RenameInfo =
            "O título da sessão segue o primeiro prompt enviado (renomeação não exposta pelo Core).";
        public const string CompactInfo =
            "A compactação de contexto é feita automaticamente pelo orçamento do Core.";
        public const string ForkInfo =
            "Fork de sessão não é exposto pela API atual do Core.";
        public const string AgentPromptInfo =
            "O prompt de sistema está configurado em appsettings (seção Agent).";
        public const string ToolSafetyInfo =
            "Ferramentas sensíveis pedem aprovação (Y/N) conforme a política do workspace.";
        public const string AgentStepsTemplate = "Limite de iterações por turno: {0}";
        public const string HudDensityInfo = "Densidade compacta (fixa).";
        public const string KeymapInfo =
            "Ctrl+C copiar/cancelar · Ctrl+V colar · Ctrl+P foco · Ctrl+T/W abas · Ctrl+PgUp/PgDn trocar aba · " +
            "Ctrl+O abrir · Ctrl+Y ID · Ctrl+L limpar · /model trocar modelo · /sair encerrar";
        // Doctor real (RF-14/BT-15): /system/doctor/backend pinga o catálogo
        // (/api/tags via TurnService) e reporta modelo ativo, versão do
        // assembly e workspace; /system/doctor/logs mostra o caminho + cauda.
        public const string DoctorBackendOnlineTemplate =
            "backend online · modelo ativo: {0} · versão: {1} · workspace: {2}";
        public const string DoctorBackendOfflineTemplate =
            "backend indisponível ({0}) · versão: {1} · workspace: {2}";
        public const string LogsInfoTemplate = "Arquivo de log: {0}";
        public const string DoctorLogsEmpty = "log vazio ou inexistente";
        public const string DoctorLogsReadFailedTemplate = "falha ao ler o log: {0}";
        public const string ContextInfoTemplate = "Contexto: {0}/{1} tokens ({2}%)";
        public const string AppearanceDark = "Escuro (atual)";
        public const string ProviderLocalLabel = "Ollama (local)";
    }

    /// <summary>Rótulos da árvore do menu "/" (estilo menu de jogo).</summary>
    public static class TuiMenu
    {
        // Segmento técnico da raiz de sistema: vive aqui porque a regra de
        // guardrail trata a palavra isolada como papel de mensagem.
        public const string SystemSegment = "system";

        // Raízes
        public const string ModelsRoot = "Modelos & Provedores";
        public const string AgentsRoot = "Agentes";
        public const string SessionRoot = "Sessões";
        public const string SystemRoot = "Sistema";
        public const string ExitRoot = "Sair";

        // /modelos/model
        public const string ModelActive = "Modelo ativo";
        public const string ModelSelect = "Selecionar modelo";
        public const string ModelParams = "Parâmetros de execução";
        public const string ModelDefault = "Definir como padrão";

        // /modelos/providers
        public const string Providers = "Provedores";
        public const string ProvidersList = "Ver provedores disponíveis";
        public const string ProvidersConnect = "Conectar um provedor";
        public const string ProvidersStatus = "Status dos provedores";

        // /modelos/local-models
        public const string LocalModels = "Modelos locais";
        public const string LocalModelsList = "Modelos baixados no PC";
        public const string LocalModelsPull = "Baixar novo modelo";
        public const string LocalModelsEndpoint = "Endpoint do servidor local";

        // /agents
        public const string AgentsSwitch = "Trocar agente ativo";
        public const string AgentsSubagents = "Subagentes";
        public const string AgentsRules = "Comportamento & Regras";
        public const string AgentsPrompt = "Ver prompt de sistema";
        public const string AgentsPermissions = "Permissões de ferramentas";
        public const string AgentsSteps = "Limite de passos do loop";

        // /session
        public const string SessionNew = "Nova sessão";
        public const string SessionResume = "Retomar sessão salva";
        public const string SessionRename = "Renomear sessão atual";
        public const string SessionCompact = "Compactar contexto";
        public const string SessionFork = "Criar fork da sessão";
        public const string SessionClear = "Limpar mensagens da conversa";
        public const string SessionContext = "Inspecionar contexto e tokens";

        // /system
        public const string ThemeAppearance = "Aparência";
        public const string ThemeColors = "Tema / cores da TUI";
        public const string ThemeDensity = "Densidade do HUD";
        public const string Keys = "Atalhos de teclado";
        public const string KeysHelp = "Ver mapa de teclas";
        public const string Doctor = "Diagnóstico do CorviCode";
        public const string DoctorBackend = "Status do backend";
        public const string DoctorLogs = "Logs recentes";

        // /exit
        public const string ExitQuit = "Encerrar CorviCode";
    }

    /// <summary>Limites de apresentação da TUI.</summary>
    public static class TuiLimits
    {
        public const int ContextWindowTokens = 32768;
        public const int TabWidth = 18;
        public const int TabNewButtonWidth = 5;
        public const int SessionTabLabelChars = 8;
        public const int ChatHorizontalPadding = 1;
        public const int ChatTurnSpacing = 1;
        public const int InputPanelMinHeight = 4;
        public const int InputPanelMaxHeight = 8;
        public const int InputInnerPaddingLeft = 1;
        public const int StatusBarHeight = 2;

        /// <summary>Teto do título exibido na aba (evita estouro da barra com títulos longos).</summary>
        public const int TabTitleChars = 32;
        public const int MenuLabelColumn = 58;
        public const int MenuMaxItemRows = 10;
        public const int MenuHeaderLines = 2;

        /// <summary>
        /// Cromo fixo do menu integrado (FIX_TUI_MENU §4): borda simples
        /// (topo+base) e rodapé de ajuda. A altura do menu é
        /// cromo + linhas de item (dinâmica, com teto em MenuMaxItemRows).
        /// </summary>
        public const int MenuBorderRows = 2;
        public const int MenuFooterRows = 1;

        /// <summary>
        /// Espaço mínimo reservado ao chat quando o menu integrado está
        /// aberto: em telas pequenas o menu cede linhas de item, nunca o
        /// histórico, o cabeçalho, o rodapé ou o campo de entrada.
        /// </summary>
        public const int MenuChatMinHeight = 3;
        public const int DraftTitleChars = 48;
        public const int CtrlCDebounceMilliseconds = 80;
        public const int ApprovalInputChars = 160;
        public const int ThinkingIntervalMilliseconds = 350;

        /// <summary>Expiração do notice da StatusBar (RF-09/RF-15; contrato §11.2 item 9).</summary>
        public const int NoticeMilliseconds = 1800;

        /// <summary>Doctor/logs: cauda real do log do host (RF-14/BT-15).</summary>
        public const int DoctorLogTailLines = 10;
        public const int DoctorLogTailBytes = 65536;
    }

    /// <summary>Glifos da TUI (contrato visual §3.2 do docs/BacklogTUI.md,
    /// fonte: constants/visual.ts GLYPHS da OpenTUI).</summary>
    // Motivação: ✓ ✗ ⚙ viram "?" em fontes monoespaçadas do Windows;
    // check/cross/gear usam ASCII (+, x, *) de propósito.
    public static class TuiGlyphs
    {
        public const string ThinBar = "▏";
        public const string InputBar = "▎";
        public const string UserBar = "▎";
        public const string StreamCursor = "▌";
        public const string Check = "+";
        public const string Cross = "x";
        public const string Gear = "*";
        public const string Play = "▶";
        public const string Dot = "●";
        public const string EmDash = "—";
        public const string Section = "─";
        public const string Close = "×";
        public const string Plus = "+";
        public const string ChevronLeft = "‹";
        public const string ChevronRight = "›";
        public static readonly string[] ThinkingFrames = [".", "..", "..."];
    }

    /// <summary>Nomes de risco das ferramentas (wire values do ToolRisk do Core).</summary>
    public static class TuiRisk
    {
        public const string ReadOnly = "ReadOnly";
        public const string Write = "Write";
        public const string Shell = "Shell";
    }

    /// <summary>Textos do esqueleto mínimo da TUI (tarefa RNF-02).</summary>
    public static class TuiSkeleton
    {
        public const string Welcome =
            "{0} — TUI\n\nEsqueleto mínimo (RNF-02): a interface rica chega nas próximas tarefas.\nPressione Esc para sair.";
        public const string ExitHint = "Esc para sair";
    }
}






