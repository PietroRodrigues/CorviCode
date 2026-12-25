import { describe, expect, it } from "bun:test"
import { COMMANDS, TEXT } from "../../src/constants"
import type { ModelListResultPayload } from "../../src/protocol/schema"
import {
  formatModelDetail,
  initialModelPickerState,
  modelPickerRows,
  modelPickerWarning,
  parseModelCommand,
  reduceModelPicker,
  resolveModelSwitchRequest,
  resolveModelTarget
} from "../../src/ui/modelPicker"

const loaded: ModelListResultPayload = {
  ok: true,
  models: [
    { name: "llama3.2:3b", sizeBytes: 2_000_000_000, quantization: "Q8_0", active: false },
    { name: "qwen3:4b", sizeBytes: 2_600_000_000, quantization: "Q4_K_M", active: true }
  ]
}

function openState(result: ModelListResultPayload = loaded, activeModel = "qwen3:4b") {
  return reduceModelPicker(initialModelPickerState, {
    kind: COMMANDS.actionKinds.modelLoaded,
    result,
    activeModel
  })
}

describe("comando /model", () => {
  it("distingue listagem, troca por nome/índice e texto comum", () => {
    expect(parseModelCommand("/model")).toEqual({ kind: "list" })
    expect(parseModelCommand("  /model  ")).toEqual({ kind: "list" })
    expect(parseModelCommand("/model qwen3:4b")).toEqual({ kind: "switch", target: "qwen3:4b" })
    expect(parseModelCommand("/model 2")).toEqual({ kind: "switch", target: "2" })
    expect(parseModelCommand("/models/active")).toEqual({ kind: "none" })
    expect(parseModelCommand("olá")).toEqual({ kind: "none" })
  })

  it("resolve índice 1-based ou nome exato/case-insensitive da última lista", () => {
    expect(resolveModelTarget("1", loaded)).toBe("llama3.2:3b")
    expect(resolveModelTarget("2", loaded)).toBe("qwen3:4b")
    expect(resolveModelTarget("QWEN3:4B", loaded)).toBe("qwen3:4b")
    expect(resolveModelTarget("inexistente:1b", loaded)).toBeUndefined()
    expect(resolveModelTarget("99", loaded)).toBeUndefined()
    expect(resolveModelTarget("1", undefined)).toBe("1")
  })

  it("avisa ao usar índice sem listagem prévia ou fora da última lista", () => {
    const parsed = parseModelCommand("/model 2")
    expect(resolveModelSwitchRequest(parsed, undefined)).toEqual({
      kind: "notice",
      message: TEXT.notices.modelIndexWithoutList
    })
    expect(resolveModelSwitchRequest(parsed, { ok: false, models: [], error: "offline" })).toEqual({
      kind: "notice",
      message: TEXT.notices.modelIndexWithoutList
    })
    expect(resolveModelSwitchRequest(parseModelCommand("/model 9"), loaded)).toEqual({
      kind: "notice",
      message: TEXT.notices.modelIndexOutOfRange
    })
    expect(resolveModelSwitchRequest(parsed, loaded)).toEqual({
      kind: "switch",
      target: "qwen3:4b"
    })
    expect(resolveModelSwitchRequest(parseModelCommand("/model qwen3:4b"), undefined)).toEqual({
      kind: "switch",
      target: "qwen3:4b"
    })
  })

  it("marca o modelo ativo e filtra por nome ou quantização", () => {
    const state = openState()
    expect(state.activeModel).toBe("qwen3:4b")
    expect(modelPickerRows(state).map(row => [row.position, row.entry.name, row.entry.active])).toEqual([
      [1, "llama3.2:3b", false],
      [2, "qwen3:4b", true]
    ])
    expect(modelPickerRows(reduceModelPicker(state, {
      kind: COMMANDS.actionKinds.modelType,
      value: "q4_k_m"
    })).map(row => row.entry.name)).toEqual(["qwen3:4b"])
    expect(formatModelDetail(loaded.models[1])).toBe("2.6 GB · Q4_K_M")
  })

  it("exibe aviso claro quando Ollama está offline ou sem modelos, sem perder o ativo", () => {
    const offline = openState({ ok: false, models: [], error: "Ollama indisponível" }, "qwen3:4b")
    expect(offline.ok).toBe(false)
    expect(offline.activeModel).toBe("qwen3:4b")
    expect(modelPickerWarning(offline)).toBe("Ollama indisponível")

    const empty = openState({ ok: true, models: [] }, "qwen3:4b")
    expect(modelPickerWarning(empty)).toContain("Nenhum modelo baixado")
  })

  it("reabre carregando e limpa seleção/filtro ao receber nova lista", () => {
    let state = reduceModelPicker(openState(), { kind: COMMANDS.actionKinds.modelClose })
    expect(state.open).toBe(false)
    state = reduceModelPicker(state, { kind: COMMANDS.actionKinds.modelOpen })
    expect(state.loading).toBe(true)
    state = reduceModelPicker(state, {
      kind: COMMANDS.actionKinds.modelLoaded,
      result: { ok: true, models: loaded.models.map(model => ({ ...model, active: false })) },
      activeModel: "llama3.2:3b"
    })
    expect(state.loading).toBe(false)
    expect(state.activeModel).toBe("llama3.2:3b")
    expect(state.index).toBe(0)
  })
})
