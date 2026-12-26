// Estado puramente local do menu "/". O reducer não conhece host nem transporte;
// ações reais ficam pendentes no estado e são consumidas pelo App/controlador.
// Convenção visual (menu de jogo): rótulo claro em português à esquerda e
// comando técnico (ou estado ativo) alinhado à direita.
import {
  COMMANDS,
  GLYPHS,
  LAYOUT,
  LIMITS,
  MODELS as MODEL_DATA,
  TEXT
} from "../constants"
import {
  childrenOf,
  filterCommands,
  moveSelection,
  pathLabel,
  resolveNode,
  type CommandNode,
  type SessionActionKind
} from "./commandCatalog"
import {
  catalogFor,
  filterCatalogItems,
  groupCatalogItems,
  INFO_PANELS,
  LOCAL_ADD_OPTION,
  PROVIDERS,
  LOCAL_MODELS,
  type CatalogItem,
  type CatalogSource,
  type InfoSource,
  type SelectionGroup
} from "./providerCatalog"
import type { ModelListEntryPayload } from "../protocol/schema"

export interface ApiKeyWindowState {
  readonly provider: string
  readonly providerId: string
  readonly value: string
  readonly returnPath: readonly string[]
}

export interface CommandMenuState {
  readonly open: boolean
  readonly path: readonly string[]
  readonly query: string
  readonly index: number
  readonly provider: string
  readonly model: string
  readonly runtime: string
  readonly agent: string
  readonly sessionLabel: string
  readonly connectedProviders: readonly string[]
  readonly apiKey: ApiKeyWindowState | undefined
  readonly localAddPath: string
  readonly localAddBrowse: boolean
  readonly pendingSessionAction: SessionActionKind | undefined
  readonly ollamaModels: readonly ModelListEntryPayload[]
  readonly ollamaModelsLoading: boolean
  readonly ollamaModelsError: string
  readonly pendingModelSwitch: string | undefined
  readonly pendingModelListRequest: boolean
}

export interface CommandMenuItem {
  readonly id: string
  readonly command?: string
  readonly label: string
  readonly detail: string
  readonly active: boolean
}

export const initialCommandMenuState: CommandMenuState = {
  open: false,
  path: [],
  query: TEXT.common.empty,
  index: LIMITS.zero,
  provider: PROVIDERS[LIMITS.zero]?.label ?? MODEL_DATA.fallbacks.provider,
  model: LOCAL_MODELS[LIMITS.zero]?.label ?? MODEL_DATA.fallbacks.model,
  runtime: MODEL_DATA.fallbacks.runtime,
  agent: MODEL_DATA.fallbacks.agent,
  sessionLabel: TEXT.tabs.newSession,
  connectedProviders: [],
  apiKey: undefined,
  localAddPath: TEXT.common.empty,
  localAddBrowse: false,
  pendingSessionAction: undefined,
  ollamaModels: [],
  ollamaModelsLoading: false,
  ollamaModelsError: TEXT.common.empty,
  pendingModelSwitch: undefined,
  pendingModelListRequest: false
}

export type CommandMenuAction =
  | { kind: typeof COMMANDS.actionKinds.type; value: string }
  | { kind: typeof COMMANDS.actionKinds.up }
  | { kind: typeof COMMANDS.actionKinds.down }
  | { kind: typeof COMMANDS.actionKinds.enter }
  | { kind: typeof COMMANDS.actionKinds.escape }
  | { kind: typeof COMMANDS.actionKinds.close }
  | { kind: typeof COMMANDS.actionKinds.apiKeyType; value: string }
  | { kind: typeof COMMANDS.actionKinds.apiKeySubmit }
  | { kind: typeof COMMANDS.actionKinds.apiKeyCancel }
  | { kind: typeof COMMANDS.actionKinds.localAddType; value: string }
  | { kind: typeof COMMANDS.actionKinds.sessionActionConsumed }
  | { kind: typeof COMMANDS.actionKinds.sessionLabelChanged; value: string }
  | { kind: typeof COMMANDS.actionKinds.modelListRequested }
  | { kind: typeof COMMANDS.actionKinds.modelListLoaded; models: readonly ModelListEntryPayload[]; activeModel: string; error?: string }
  | { kind: typeof COMMANDS.actionKinds.modelListFailed; message: string }
  | { kind: typeof COMMANDS.actionKinds.modelSwitchConsumed }
  | { kind: typeof COMMANDS.actionKinds.modelListRequestConsumed }

function closed(state: CommandMenuState): CommandMenuState {
  return {
    ...state,
    open: false,
    path: [],
    query: TEXT.common.empty,
    index: LIMITS.zero,
    apiKey: undefined,
    localAddBrowse: false
  }
}

function formatOllamaModelDetail(entry: ModelListEntryPayload): string {
  const parts: string[] = []
  if (entry.sizeBytes && entry.sizeBytes > LIMITS.zero) {
    const gigabytes = entry.sizeBytes / TEXT.modelPicker.bytesDivisor
    parts.push(`${gigabytes.toFixed(LIMITS.one)}${TEXT.modelPicker.bytesUnit}`)
  }
  if (entry.quantization) parts.push(entry.quantization)
  return parts.join(TEXT.modelPicker.separator)
}

function bracketed(value: string): string {
  return `${TEXT.common.openBracket}${value}${TEXT.common.closeBracket}`
}

// Estado ativo exibido à direita dos itens da raiz; sem estado, o segmento.
function rootStatus(state: CommandMenuState, segment: string): string {
  switch (segment) {
    case COMMANDS.segments.modelos:
      return bracketed(`${state.model}${TEXT.common.separator}${state.runtime}`)
    case COMMANDS.segments.agents:
      return bracketed(state.agent)
    case COMMANDS.segments.session:
      return bracketed(state.sessionLabel)
    default:
      return segment
  }
}

function catalogItemsFor(state: CommandMenuState, source: CatalogSource): CatalogItem[] {
  if (source === COMMANDS.catalogKinds.ollamaModels) {
    return state.ollamaModels.map(entry => ({
      id: entry.name,
      label: entry.name,
      detail: formatOllamaModelDetail(entry),
      group: TEXT.modelPicker.title
    }))
  }

  return [...catalogFor(source)]
}

function isActive(state: CommandMenuState, source: CatalogSource, item: CatalogItem): boolean {
  switch (source) {
    case COMMANDS.catalogKinds.providers:
      return item.label === state.provider || state.connectedProviders.includes(item.id)
    case COMMANDS.catalogKinds.localModels:
      return item.label === state.model
    case COMMANDS.catalogKinds.ollamaModels:
      return item.id === state.model || item.label === state.model
    case COMMANDS.catalogKinds.agents:
      return item.id === state.agent
    default:
      return false
  }
}

function infoItems(state: CommandMenuState, source: InfoSource): CommandMenuItem[] {
  const dynamic: CommandMenuItem[] = []

  if (source === COMMANDS.catalogKinds.providerStatus) {
    dynamic.push(
      {
        id: COMMANDS.catalogKinds.provider,
        label: TEXT.menuInfo.activeProvider,
        detail: state.provider,
        active: true
      },
      {
        id: COMMANDS.catalogKinds.connected,
        label: TEXT.menuInfo.connectedVisual,
        detail: state.connectedProviders.join(TEXT.common.commaSpace) || TEXT.menuInfo.none,
        active: state.connectedProviders.length > LIMITS.zero
      }
    )
  }

  if (
    source === COMMANDS.catalogKinds.modelParams ||
    source === COMMANDS.catalogKinds.sessionContext
  ) {
    dynamic.push({
      id: COMMANDS.catalogKinds.model,
      label: TEXT.menuInfo.activeModel,
      detail: state.model,
      active: true
    })
  }

  if (
    source === COMMANDS.catalogKinds.agentPrompt ||
    source === COMMANDS.catalogKinds.agentSteps
  ) {
    dynamic.push({
      id: COMMANDS.catalogKinds.agent,
      label: TEXT.menuInfo.activeAgent,
      detail: state.agent,
      active: true
    })
  }

  const rows: CommandMenuItem[] = [
    ...dynamic,
    ...INFO_PANELS[source].map(info => ({
      id: info.label,
      label: info.label,
      detail: info.detail,
      active: false
    }))
  ]

  const term = state.query.trim().toLowerCase()
  if (term.length === LIMITS.zero) return rows
  return rows.filter(row =>
    `${row.label}${GLYPHS.space}${row.detail}`.toLowerCase().includes(term))
}

export function visibleItems(state: CommandMenuState): CommandMenuItem[] {
  if (state.apiKey) return []

  if (state.path.length === LIMITS.zero) {
    // Raiz: rótulo em português à esquerda; estado ativo (ou segmento) à direita.
    return filterCommands(state.query).map(command => ({
      id: command.command,
      command: command.command,
      label: command.description,
      detail: rootStatus(state, command.segment),
      active: false
    }))
  }

  const node = resolveNode(state.path)
  if (!node) return []

  if (node.kind === COMMANDS.nodeKinds.group) {
    const term = state.query.trim().toLowerCase()
    // Submenu: o caminho já está no cabeçalho; cada linha mostra o rótulo claro
    // à esquerda e o comando técnico (segmento) à direita.
    const children = childrenOf(node).map(child => ({
      id: child.command,
      command: child.command,
      label: child.description,
      detail: child.segment,
      active: false
    }))

    if (term.length === LIMITS.zero) return children
    return children.filter(child =>
      `${child.command}${GLYPHS.space}${child.label}${GLYPHS.space}${child.detail}`
        .toLowerCase()
        .includes(term))
  }

  if (node.kind === COMMANDS.nodeKinds.localAdd) {
    return [
      {
        id: LOCAL_ADD_OPTION.id,
        label: LOCAL_ADD_OPTION.label,
        detail: LOCAL_ADD_OPTION.detail,
        active: state.localAddBrowse
      }
    ]
  }

  if (node.kind === COMMANDS.nodeKinds.info) {
    return infoItems(state, node.source as InfoSource)
  }

  // Ações são disparadas pelo submenu pai e nunca viram uma tela própria.
  if (node.kind === COMMANDS.nodeKinds.action) return []

  const source = node.source as CatalogSource
  return filterCatalogItems(catalogItemsFor(state, source), state.query).map(item => ({
    id: item.id,
    label: item.label,
    detail: item.detail,
    active: isActive(state, source, item)
  }))
}

export function currentNode(state: CommandMenuState): CommandNode | undefined {
  return resolveNode(state.path)
}

export function selectionGroups(state: CommandMenuState): SelectionGroup[] {
  const node = resolveNode(state.path)
  if (
    !node ||
    (node.kind !== COMMANDS.nodeKinds.selection && node.kind !== COMMANDS.nodeKinds.connect)
  ) {
    return []
  }
  return groupCatalogItems(catalogItemsFor(state, node.source as CatalogSource), state.query)
}

export function menuHeaderLabel(state: CommandMenuState): string {
  return `${pathLabel(state.path)}${TEXT.common.separator}${visibleItems(state).length}${TEXT.menu.headerSuffix}`
}

export function currentBreadcrumb(state: CommandMenuState): string {
  const filter =
    state.query.trim().length > LIMITS.zero
      ? `${TEXT.menu.filterPrefix}${state.query.trim()}${TEXT.common.quote}`
      : TEXT.common.empty
  return `${menuHeaderLabel(state)}${filter}`
}

function openApiKey(state: CommandMenuState, selected: CommandMenuItem): CommandMenuState {
  const node = currentNode(state)
  const source = (node?.source ?? COMMANDS.catalogKinds.providers) as CatalogSource
  const provider = catalogItemsFor(state, source).find(item => item.id === selected.id)
  const label = provider?.label ?? selected.label

  return {
    ...state,
    query: TEXT.common.empty,
    index: LIMITS.zero,
    apiKey: {
      provider: label,
      providerId: provider?.id ?? selected.id,
      value: TEXT.common.empty,
      returnPath: state.path
    }
  }
}

function submitApiKey(state: CommandMenuState): CommandMenuState {
  const key = state.apiKey
  if (!key) return state

  return {
    ...state,
    open: true,
    path: key.returnPath,
    query: TEXT.common.empty,
    index: LIMITS.zero,
    provider: key.provider,
    connectedProviders: [...new Set([...state.connectedProviders, key.providerId])],
    apiKey: undefined
  }
}

function cancelApiKey(state: CommandMenuState): CommandMenuState {
  const key = state.apiKey
  if (!key) return state

  return {
    ...state,
    open: true,
    path: key.returnPath,
    query: TEXT.common.empty,
    index: LIMITS.zero,
    apiKey: undefined
  }
}

export function reduceCommandMenu(
  state: CommandMenuState,
  action: CommandMenuAction
): CommandMenuState {
  switch (action.kind) {
    case COMMANDS.actionKinds.type:
      if (state.apiKey) return { ...state, apiKey: { ...state.apiKey, value: action.value } }
      return { ...state, open: true, query: action.value, index: LIMITS.zero }

    case COMMANDS.actionKinds.apiKeyType:
      if (!state.apiKey) return state
      return { ...state, apiKey: { ...state.apiKey, value: action.value } }

    case COMMANDS.actionKinds.localAddType:
      return { ...state, localAddPath: action.value }

    case COMMANDS.actionKinds.sessionActionConsumed:
      return { ...state, pendingSessionAction: undefined }

    case COMMANDS.actionKinds.sessionLabelChanged:
      return action.value === state.sessionLabel
        ? state
        : { ...state, sessionLabel: action.value }

    case COMMANDS.actionKinds.modelListRequested:
      return { ...state, ollamaModelsLoading: true, ollamaModelsError: TEXT.common.empty, pendingModelListRequest: false }

    case COMMANDS.actionKinds.modelListLoaded:
      return {
        ...state,
        ollamaModelsLoading: false,
        ollamaModels: [...action.models],
        ollamaModelsError: action.error ?? TEXT.common.empty,
        model: action.activeModel || state.model
      }

    case COMMANDS.actionKinds.modelListFailed:
      return {
        ...state,
        ollamaModelsLoading: false,
        ollamaModels: [],
        ollamaModelsError: action.message
      }

    case COMMANDS.actionKinds.modelSwitchConsumed:
      return { ...state, pendingModelSwitch: undefined }

    case COMMANDS.actionKinds.modelListRequestConsumed:
      return { ...state, pendingModelListRequest: false }

    case COMMANDS.actionKinds.apiKeySubmit:
      return submitApiKey(state)

    case COMMANDS.actionKinds.apiKeyCancel:
      return cancelApiKey(state)

    case COMMANDS.actionKinds.up:
    case COMMANDS.actionKinds.down:
      if (state.apiKey) return state
      return {
        ...state,
        index: moveSelection(
          state.index,
          visibleItems(state).length,
          action.kind === COMMANDS.actionKinds.up ? LAYOUT.cursorStart : LIMITS.one
        )
      }

    case COMMANDS.actionKinds.enter: {
      if (state.apiKey) return submitApiKey(state)

      const items = visibleItems(state)
      const selected = items[state.index]
      if (!selected) return state

      const node = currentNode(state)
      if (!node) {
        const command = filterCommands(state.query).find(entry => entry.command === selected.id)
        if (!command) return state
        const nextState = {
          ...state,
          path: [command.segment],
          query: TEXT.common.empty,
          index: LIMITS.zero
        }
        return descendInto(state, nextState, command)
      }

      if (node.kind === COMMANDS.nodeKinds.group) {
        const child = childrenOf(node).find(entry => entry.command === selected.id)
        if (!child) return state

        // Folhas de ação são disparadas no próprio Enter: não existe um nível
        // visual abaixo delas para onde o menu possa descer.
        if (child.kind === COMMANDS.nodeKinds.action) {
          return closed({ ...state, pendingSessionAction: child.action })
        }

        const nextState = {
          ...state,
          path: [...state.path, child.segment],
          query: TEXT.common.empty,
          index: LIMITS.zero
        }
        return descendInto(state, nextState, child)
      }

      if (node.kind === COMMANDS.nodeKinds.connect) {
        return openApiKey(state, selected)
      }

      if (node.kind === COMMANDS.nodeKinds.localAdd) {
        return { ...state, localAddBrowse: !state.localAddBrowse }
      }

      if (node.kind === COMMANDS.nodeKinds.selection) {
        const source = node.source as CatalogSource
        if (source === COMMANDS.catalogKinds.providers) {
          return closed({ ...state, provider: selected.label })
        }
        if (source === COMMANDS.catalogKinds.localModels) {
          return closed({ ...state, model: selected.label })
        }
        if (source === COMMANDS.catalogKinds.ollamaModels) {
          return closed({ ...state, model: selected.id, pendingModelSwitch: selected.id })
        }
        if (source === COMMANDS.catalogKinds.agents) {
          return closed({ ...state, agent: selected.id })
        }
        // Subagentes e temas são apenas visuais nesta demo: fecham o menu.
      }

      // Painéis informativos apenas fecham: nada é enviado ao host.
      return closed(state)
    }

    case COMMANDS.actionKinds.escape:
      if (state.apiKey) return cancelApiKey(state)
      if (state.path.length > LIMITS.zero) {
        return {
          ...state,
          path: state.path.slice(LIMITS.zero, LAYOUT.cursorStart),
          query: TEXT.common.empty,
          index: LIMITS.zero,
          localAddBrowse: false
        }
      }
      return closed(state)

    case COMMANDS.actionKinds.close:
      return closed(state)
  }
}

// Ao descer para uma seleção do Ollama, pede a lista atualizada ao controlador.
function descendInto(
  _state: CommandMenuState,
  nextState: CommandMenuState,
  node: CommandNode
): CommandMenuState {
  if (
    node.kind === COMMANDS.nodeKinds.selection &&
    node.source === COMMANDS.catalogKinds.ollamaModels
  ) {
    return {
      ...nextState,
      pendingModelListRequest: true,
      ollamaModelsLoading: true,
      ollamaModelsError: TEXT.common.empty
    }
  }
  return nextState
}