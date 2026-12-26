// Textos exibidos na interface e mensagens de log da TUI.

// Origem: rótulos, avisos e mensagens de UI/log
// Finalidade: todas as strings em português usadas pelos componentes.
export const TEXT = {
  common: {
    empty: "",
    separator: " · ",
    commaSpace: ", ",
    ellipsis: "…",
    slash: "/",
    quote: '"',
    openBracket: "[",
    closeBracket: "]",
    newline: "\n"
  },
  ids: {
    separator: "-",
    prefixes: {
      user: "user",
      assistant: "assistant",
      system: "system",
      thought: "thought",
      tool: "tool",
      snapshot: "snapshot"
    }
  },
  environment: {
    shortcuts: "Ctrl+C copiar/cancelar · Ctrl+T/W abas · Ctrl+O abrir · Ctrl+Y ID · Ctrl+L limpar · /sair encerrar",
    currentDirectory: ".",
    headRefPattern: "^ref:\\s*refs/heads/(.+)$",
    multilineFlag: "m",
    unknownBranch: "—",
    adminBadge: "ADM",
    standardUser: "Usuário padrão",
    gitPrefix: " · git: ",
    headRefPrefix: "ref: refs/heads/",
    detachedPrefix: "HEAD@",
    detachedCommentPrefix: "#"
  },
  logs: {
    tuiMounted: "TUI montada",
    tuiBoot: "inicialização da TUI",
    tuiStopping: "encerrando TUI",
    tuiStopped: "TUI encerrada",
    shutdownFailure: "falha no encerramento",
    backendStarted: "backend iniciado",
    backendStopping: "encerrando backend",
    backendExited: "backend encerrado",
    backendStartFailure: "falha ao iniciar o backend",
    backendError: "erro do backend",
    socketConnected: "cliente conectado ao serviço local",
    socketConnecting: "conectando ao serviço local",
    socketClosed: "conexão com o serviço local encerrada",
    socketUnavailable: "serviço local indisponível",
    stdioSelected: "endpoint ausente; usando o backend em stdio",
    stdioCommand: "comando do backend",
    endpointResolved: "endpoint resolvido",
    endpointMissing: "endpoint ausente",
    transportSelected: "transporte selecionado",
    transportFallback: "fallback para stdio",
    sending: "enviando",
    sessionStarted: "sessão iniciada",
    uncaughtException: "uncaughtException",
    unhandledRejection: "unhandledRejection",
    stderrPrefix: "[backend stderr]",
    timestampOpen: "[",
    timestampClose: "] "
  },
  errors: {
    backendNotFound: "Backend C# não encontrado: ",
    buildHint: "Rode: dotnet build Pi.sln --configuration Debug",
    backendStartFailed: "Falha ao iniciar o backend: ",
    invalidBackendLine: "Linha inválida do backend: ",
    invalidEndpoint: "Endpoint local inválido: ",
    socketFailure: "Falha na conexão com o serviço local: "
  },
  session: {
    name: "Sessão Pi",
    errorTextPrefix: "[",
    errorTextSeparator: "] "
  },
  decisions: {
    approved: "aprovado pelo usuário",
    denied: "negado pelo usuário"
  },
  chat: {
    thoughtPrefix: "pensamento · ",
    toolFallbackName: "ferramenta",
    jumpLatest: "Jump to latest ↓",
    emptyTitle: "Pi",
    emptyHint: "Assistente local · Ollama · digite abaixo para começar",
    thinkingPrefix: "pensando",
    markdown: {
      fence: "```",
      tablePattern: "(^|\\n)\\s*\\|.*\\|\\s*(\\n|$)",
      headingPattern: "(^|\\n)\\s{0,3}#{1,6}\\s"
    }
  },
  input: {
    placeholderBusy: "Gerando… Esc para cancelar",
    placeholderIdle: "Digite sua mensagem..."
  },
  statusBar: {
    contextLabel: "Contexto: ",
    percent: "%",
    noticePrefix: "  "
  },
  menu: {
    title: "CorviCode · Menu",
    search: "Search ",
    searchPlaceholder: "digite no campo abaixo...",
    esc: "esc",
    noMatches: "Nenhum item corresponde ao filtro.",
    footer: "↑↓ navegar · ← voltar · → confirmar · Enter abrir · Esc fechar",
    connectedSuffix: " · conectado: ",
    headerSuffix: " item(ns)",
    filterPrefix: ' · filtro: "',
    pathLabel: "Caminho: ",
    pinnedBrowse: "Busca visual · nenhum arquivo lido",
    pinnedIdle: "Enter: buscar diretório (visual)",
    selectionFooter: "↑↓ navegar · Enter selecionar · Esc voltar · filtro no campo",
    subtitles: {
      modelos: "Modelos & Provedores",
      model: "Modelo ativo",
      providers: "Provedores",
      "local-models": "Modelos locais (Ollama)",
      agents: "Agentes",
      switch: "Trocar agente ativo",
      subagents: "Subagentes",
      rules: "Comportamento & Regras",
      session: "Sessões",
      system: "Sistema",
      theme: "Aparência",
      keys: "Atalhos de teclado",
      doctor: "Diagnóstico do Harness",
      exit: "Sair"
    },
    sectionPrefix: "─ "
  },
  modelPicker: {
    title: "Modelos instalados no Ollama",
    close: "esc",
    label: "Filtro ",
    placeholder: "digite um nome ou escolha um modelo abaixo",
    activePrefix: "Ativo: ",
    loading: "Consultando /api/tags no Ollama...",
    empty: "Nenhum modelo baixado. Rode: ollama pull qwen3:4b",
    offline: "Ollama offline ou indisponivel. O modelo ativo foi mantido.",
    hint: "Enter trocar o modelo ativo - ↑↓ escolher - Esc fechar - /model <nome|indice>",
    activeMarker: "●",
    bytesDivisor: 1_000_000_000,
    bytesUnit: " GB",
    separator: " · "
  },
  sessionList: {
    messageSingular: " mensagem",
    messagePlural: " mensagens"
  },
  tabs: {
    newSession: "New session",
    hint: "Ctrl+T nova · Ctrl+W fechar · Ctrl+Y copiar ID · Ctrl+O abrir"
  },
  sessionOpen: {
    title: "Abrir sessão",
    close: "esc",
    label: "ID ",
    placeholder: "cole um ID ou escolha uma sessão salva",
    empty: "Nenhuma sessão salva corresponde ao filtro.",
    unknownHint: "ID desconhecido abre uma sessão vazia",
    hint: "Enter abrir · ↑↓ escolher · Esc fechar"
  },
  menuInfo: {
    activeProvider: "Provedor ativo",
    connectedVisual: "Conectados (visual)",
    activeModel: "Modelo ativo",
    activeAgent: "Agente ativo",
    none: "nenhum",
    connection: "Conexão",
    connectionDetail: "demonstração visual",
    hostSend: "Envio ao host",
    hostSendDetail: "nenhum por enquanto",
    sandbox: "Sandbox",
    sandboxDetail: "visual · sem execução",
    approval: "Aprovação",
    approvalDetail: "Y / N / Esc",
    demoOnly: "apenas demonstração visual",
    history: "Histórico mantido",
    messagesUnit: " mensagens",
    numberLocale: "de-DE",
    contextWindow: "Janela de contexto",
    contextWindowDetail: " tokens (visual)",
    iterations: "Iterações de ferramenta",
    iterationsDetail: " por turno",
    tools: "Ferramentas",
    transport: "Transporte",
    transportDetail: "NDJSON v1 · demonstração, sem envio",
    tui: "TUI",
    tuiDetail: "ativa",
    detailSeparator: " - ",
    backend: "Backend .NET 11",
    backendDetail: "não consultado nesta demo",
    runtime: "Runtime de execução",
    runtimeDetail: "num_ctx / think (visual)",
    endpoint: "Endpoint do Ollama",
    endpointDetail: "http://127.0.0.1:11434",
    prompt: "Prompt de sistema",
    promptDetail: "gerenciado pelo harness",
    steps: "Limite de passos do loop",
    stepsDetail: "configurado no harness",
    density: "Densidade do HUD",
    densityDetail: "compacta (visual)",
    keymap: "Mapa de teclas",
    keymapDetail: "Ctrl+T/W abas · Ctrl+O abrir · Ctrl+Y ID · Ctrl+L limpar",
    logs: "Logs recentes / versão",
    logsDetail: "visual · sem leitura do host"
  },
  apiKey: {
    close: "esc",
    label: "API key ",
    placeholder: "digite apenas para a demonstração",
    submit: " Submit ",
    footer: "Enter confirma · nada é enviado ao host"
  },
  approval: {
    title: "Permitir esta ferramenta?",
    hint: "[Y] aprovar   [N/Esc] negar",
    riskLabels: {
      ReadOnly: "somente leitura",
      Write: "escrita",
      Shell: "comando"
    }
  },
  notices: {
    modelSwitchedPrefix: "Modelo ativo: ",
    modelNotFound: "Modelo nao encontrado no Ollama.",
    modelIndexWithoutList:
      "Rode /model antes de usar um índice, ou informe o nome exato do modelo.",
    modelIndexOutOfRange:
      "Índice fora da última lista de /model; rode /model para atualizar ou informe o nome exato.",
    copied: "Copiado!",
    copyFailed: "Não foi possível copiar",
    invalidSessionId: "ID de sessão inválido",
    noActiveSession: "Nenhuma aba ativa",
    turnCancelled: "Turno cancelado",
    exitHint: "Use /sair para encerrar",
    modelDefaultSaved: "Modelo definido como padrão (visual)",
    sessionRenamed: "Sessão renomeada (visual)",
    backendStoppedWithSignalClose: ")"
  },
  metrics: {
    fallbackDuration: "—",
    fallbackAgent: "agente",
    fallbackModel: "modelo",
    fallbackRate: "0.0",
    millisecondsUnit: " ms",
    secondsUnit: " s",
    tokensPerSecondUnit: " tok/s"
  }
} as const


