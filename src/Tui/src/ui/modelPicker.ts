// Comando /model e estado puro do seletor de modelos instalados no Ollama.
// Nenhum nome de modelo é hardcoded: a lista vem de model_list_result.
import { COMMANDS, LIMITS, TEXT } from "../constants"
import type {
  ModelListEntryPayload,
  ModelListResultPayload
} from "../protocol/schema"
import { moveSelection } from "./commandCatalog"

export type ModelCommand =
  | { readonly kind: "list" }
  | { readonly kind: "switch"; readonly target: string }
  | { readonly kind: "none" }

export type ModelSwitchRequest =
  | { readonly kind: "switch"; readonly target: string }
  | { readonly kind: "notice"; readonly message: string }

export interface ModelPickerState {
  readonly open: boolean
  readonly query: string
  readonly index: number
  readonly loading: boolean
  readonly ok: boolean
  readonly models: readonly ModelListEntryPayload[]
  readonly error: string
  readonly activeModel: string
}

export type ModelPickerAction =
  | { readonly kind: typeof COMMANDS.actionKinds.modelOpen }
  | {
      readonly kind: typeof COMMANDS.actionKinds.modelLoaded
      readonly result: ModelListResultPayload
      readonly activeModel: string
    }
  | { readonly kind: typeof COMMANDS.actionKinds.modelFailed; readonly message: string }
  | { readonly kind: typeof COMMANDS.actionKinds.modelType; readonly value: string }
  | { readonly kind: typeof COMMANDS.actionKinds.modelUp }
  | { readonly kind: typeof COMMANDS.actionKinds.modelDown }
  | { readonly kind: typeof COMMANDS.actionKinds.modelEscape }
  | { readonly kind: typeof COMMANDS.actionKinds.modelClose }

export const initialModelPickerState: ModelPickerState = {
  open: false,
  query: TEXT.common.empty,
  index: LIMITS.zero,
  loading: false,
  ok: true,
  models: [],
  error: TEXT.common.empty,
  activeModel: TEXT.common.empty
}

export function parseModelCommand(raw: string): ModelCommand {
  const trimmed = raw.trim()
  const prefix = COMMANDS.slash.model
  if (!trimmed.startsWith(prefix)) return { kind: "none" }

  const rest = trimmed.slice(prefix.length)
  if (rest.length === LIMITS.zero) return { kind: "list" }
  if (!/^\s/.test(rest)) return { kind: "none" }

  const target = rest.trim()
  return target.length > LIMITS.zero ? { kind: "switch", target } : { kind: "list" }
}

// Índice é 1-based e refere-se à lista completa (antes do filtro).
export function resolveModelTarget(
  target: string,
  result: ModelListResultPayload | undefined
): string | undefined {
  if (!result || !result.ok || result.models.length === LIMITS.zero) return target

  if (/^\d+$/.test(target)) {
    const index = Number(target) - LIMITS.one
    return result.models[index]?.name
  }

  const exact = result.models.find(model => model.name === target)
  if (exact) return exact.name

  const lower = target.toLowerCase()
  return result.models.find(model => model.name.toLowerCase() === lower)?.name
}

// Índice numérico depende da última listagem: sem ela, orienta o usuário antes
// de enviar um nome inválido ao backend.
export function resolveModelSwitchRequest(
  command: ModelCommand,
  lastList: ModelListResultPayload | undefined
): ModelSwitchRequest {
  if (command.kind !== "switch") {
    return { kind: "notice", message: TEXT.common.empty }
  }

  const numeric = /^\d+$/.test(command.target)
  if (numeric && (!lastList || !lastList.ok || lastList.models.length === LIMITS.zero)) {
    return { kind: "notice", message: TEXT.notices.modelIndexWithoutList }
  }

  const resolved = resolveModelTarget(command.target, lastList)
  if (numeric && !resolved) {
    return { kind: "notice", message: TEXT.notices.modelIndexOutOfRange }
  }

  return { kind: "switch", target: resolved ?? command.target }
}

export function modelPickerRows(
  state: ModelPickerState
): readonly { readonly entry: ModelListEntryPayload; readonly position: number }[] {
  const term = state.query.trim().toLowerCase()
  const rows = state.models.map((entry, offset) => ({ entry, position: offset + LIMITS.one }))

  if (term.length === LIMITS.zero) return rows
  return rows.filter(({ entry }) =>
    [entry.name, entry.quantization, entry.family]
      .filter((value): value is string => typeof value === "string")
      .some(value => value.toLowerCase().includes(term)))
}

export function formatModelDetail(entry: ModelListEntryPayload): string {
  const parts: string[] = []
  if (entry.sizeBytes && entry.sizeBytes > LIMITS.zero) {
    const gigabytes = entry.sizeBytes / TEXT.modelPicker.bytesDivisor
    parts.push(`${gigabytes.toFixed(LIMITS.one)}${TEXT.modelPicker.bytesUnit}`)
  }
  if (entry.quantization) parts.push(entry.quantization)
  return parts.join(TEXT.modelPicker.separator)
}

export function modelPickerWarning(state: ModelPickerState): string {
  if (state.loading) return TEXT.modelPicker.loading
  if (!state.ok) return state.error || TEXT.modelPicker.offline
  if (state.models.length === LIMITS.zero) return TEXT.modelPicker.empty
  return TEXT.common.empty
}

export function reduceModelPicker(
  state: ModelPickerState,
  action: ModelPickerAction
): ModelPickerState {
  switch (action.kind) {
    case COMMANDS.actionKinds.modelOpen:
      return { ...initialModelPickerState, open: true, loading: true }

    case COMMANDS.actionKinds.modelLoaded: {
      const active =
        action.result.models.find(model => model.active)?.name ?? action.activeModel
      return {
        ...state,
        open: true,
        loading: false,
        ok: action.result.ok,
        models: [...action.result.models],
        error: action.result.error ?? TEXT.common.empty,
        activeModel: active,
        query: TEXT.common.empty,
        index: LIMITS.zero
      }
    }

    case COMMANDS.actionKinds.modelFailed:
      return {
        ...state,
        open: true,
        loading: false,
        ok: false,
        models: [],
        error: action.message,
        query: TEXT.common.empty,
        index: LIMITS.zero
      }

    case COMMANDS.actionKinds.modelType:
      return { ...state, query: action.value, index: LIMITS.zero }

    case COMMANDS.actionKinds.modelUp:
    case COMMANDS.actionKinds.modelDown:
      return {
        ...state,
        index: moveSelection(
          state.index,
          modelPickerRows(state).length,
          action.kind === COMMANDS.actionKinds.modelUp ? -1 : LIMITS.one
        )
      }

    case COMMANDS.actionKinds.modelEscape:
    case COMMANDS.actionKinds.modelClose:
      return { ...state, open: false }
  }
}
