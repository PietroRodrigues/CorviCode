// Comandos, teclas e identificadores do menu "/".

import { COMMAND_TREE } from "./commandTree"

// Origem: atalhos do menu e ações internas
// Finalidade: teclas, sinais, fontes e ações do menu local.
export const COMMANDS = {
  slash: {
    prefix: "/",
    root: "/",
    modelos: "/modelos",
    modelosModel: "/modelos/model",
    modelosModelSelect: "/modelos/model/select",
    modelosProviders: "/modelos/providers",
    modelosLocalModels: "/modelos/local-models",
    model: "/model",
    agents: "/agents",
    session: "/session",
    system: "/system",
    exit: ["/sair", "/exit"]
  },
  segments: {
    modelos: "modelos",
    model: "model",
    select: "select",
    params: "params",
    default: "default",
    providers: "providers",
    list: "list",
    connect: "connect",
    status: "status",
    localModels: "local-models",
    pull: "pull",
    endpoint: "endpoint",
    agents: "agents",
    switch: "switch",
    subagents: "subagents",
    rules: "rules",
    prompt: "prompt",
    permissions: "permissions",
    steps: "steps",
    session: "session",
    new: "new",
    resume: "resume",
    rename: "rename",
    clear: "clear",
    context: "context",
    system: "system",
    theme: "theme",
    colors: "colors",
    density: "density",
    keys: "keys",
    help: "help",
    doctor: "doctor",
    backend: "backend",
    logs: "logs",
    exit: "exit",
    quit: "quit"
  },
  adminSources: {
    windows: "windows-net-session",
    posix: "posix-uid",
    unknown: "unknown"
  },
  platforms: {
    windows: "win32"
  },
  process: {
    dotnet: "dotnet",
    build: "build",
    configurationFlag: "--configuration",
    debugConfiguration: "Debug",
    bridge: "--bridge",
    stdio: "stdio",
    net: "net",
    netSession: "session",
    clip: "clip"
  },
  ctrlC: {
    copy: "copy",
    cancel: "cancel",
    none: "none"
  },
  keys: {
    approve: "y",
    approveUpper: "Y",
    deny: "n",
    denyUpper: "N",
    escape: "escape",
    esc: "esc",
    focusInput: "p",
    clearContext: "l",
    copy: "c",
    newTab: "t",
    closeTab: "w",
    nextTab: "pagedown",
    previousTab: "pageup",
    openSession: "o",
    copySessionId: "y",
    tabDigits: ["1", "2", "3", "4", "5", "6", "7", "8", "9"],
    up: "up",
    down: "down",
    left: "left",
    right: "right"
  },
  signals: {
    interrupt: "SIGINT",
    terminate: "SIGTERM",
    hangup: "SIGHUP",
    break: "SIGBREAK",
    kill: "SIGKILL",
    exitSignals: ["SIGINT", "SIGTERM", "SIGHUP", "SIGBREAK"]
  },
  // Identificadores internos de ações/kinds: literais de código, não textos de UI.
  actionKinds: {
    event: "event",
    submit: "submit",
    cancel: "cancel",
    decision: "decision",
    clear: "clear",
    status: "status",
    jump: "jump",
    system: "system",
    type: "type",
    up: "up",
    down: "down",
    enter: "enter",
    escape: "escape",
    close: "close",
    apiKeyType: "apiKeyType",
    apiKeySubmit: "apiKeySubmit",
    apiKeyCancel: "apiKeyCancel",
    localAddType: "localAddType",
    modelType: "modelType",
    modelUp: "modelUp",
    modelDown: "modelDown",
    modelEscape: "modelEscape",
    modelSubmit: "modelSubmit",
    modelLoaded: "modelLoaded",
    modelFailed: "modelFailed",
    modelOpen: "modelOpen",
    modelClose: "modelClose",
    sessionSwitch: "sessionSwitch",
    sessionActionConsumed: "sessionActionConsumed",
    sessionLabelChanged: "sessionLabelChanged",
    modelListRequested: "modelListRequested",
    modelListRequestConsumed: "modelListRequestConsumed",
    modelListLoaded: "modelListLoaded",
    modelListFailed: "modelListFailed",
    modelSwitchConsumed: "modelSwitchConsumed"
  },
  nodeKinds: {
    group: "group",
    selection: "selection",
    connect: "connect",
    localAdd: "local-add",
    action: "action",
    info: "info",
    root: "root"
  },
  // Ações disparadas pelo menu; o App traduz cada uma no controlador.
  sessionActions: {
    open: "open",
    new: "new",
    clear: "clear",
    rename: "rename",
    modelDefault: "modelDefault",
    quit: "quit"
  },
  catalogKinds: {
    providers: "providers",
    localModels: "localModels",
    ollamaModels: "ollamaModels",
    agents: "agents",
    subagents: "subagents",
    appearances: "appearances",
    providerStatus: "providerStatus",
    toolSafety: "toolSafety",
    modelParams: "modelParams",
    ollamaEndpoint: "ollamaEndpoint",
    agentPrompt: "agentPrompt",
    agentSteps: "agentSteps",
    sessionContext: "sessionContext",
    systemHealth: "systemHealth",
    systemLogs: "systemLogs",
    hudDensity: "hudDensity",
    keymap: "keymap",
    provider: "provider",
    agent: "agent",
    runtime: "runtime",
    connected: "connected",
    model: "model"
  },
  nodeEvents: {
    uncaughtException: "uncaughtException",
    unhandledRejection: "unhandledRejection"
  },
  // Valores aceitos por APIs externas (OpenTUI/Node) e por chaves dinâmicas.
  apiValues: {
    column: "column",
    row: "row",
    flexEnd: "flex-end",
    right: "right",
    single: "single",
    regexCaseInsensitive: "i",
    functionType: "function"
  },
  tree: COMMAND_TREE
} as const


