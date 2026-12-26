import { describe, expect, it } from "bun:test"
import { COMMANDS } from "../../src/constants"
import type { CommandMenuState } from "../../src/ui/commandMenuState"
import {
  initialCommandMenuState,
  menuHeaderLabel,
  reduceCommandMenu,
  selectionGroups,
  visibleItems
} from "../../src/ui/commandMenuState"

function open(query = "", base: CommandMenuState = initialCommandMenuState): CommandMenuState {
  return reduceCommandMenu(base, { kind: "type", value: query })
}

function select(state: CommandMenuState, command: string): CommandMenuState {
  const target = visibleItems(state).findIndex(entry => entry.id === command)
  if (target < 0) throw new Error(`Comando não encontrado: ${command}`)

  let current = state
  while (current.index !== target) {
    current = reduceCommandMenu(current, { kind: "down" })
  }
  return reduceCommandMenu(current, { kind: "enter" })
}

function descend(state: CommandMenuState, commands: readonly string[]): CommandMenuState {
  let current = state
  for (const command of commands) {
    current = select(current, command)
  }
  return current
}

describe('menu de comandos "/"', () => {
  it("oferece a árvore raiz com rótulo à esquerda e estado ativo à direita", () => {
    const state = open()
    const rows = visibleItems(state)

    expect(rows.map(item => item.label)).toEqual([
      "Modelos & Provedores",
      "Agentes",
      "Sessões",
      "Sistema",
      "Sair"
    ])
    expect(rows.map(item => item.detail)).toEqual([
      `[${initialCommandMenuState.model} · ${initialCommandMenuState.runtime}]`,
      `[${initialCommandMenuState.agent}]`,
      `[${initialCommandMenuState.sessionLabel}]`,
      "system",
      "exit"
    ])
  })

  it("navega por setas e Enter pelos subcomandos com comando técnico à direita", () => {
    let state = open()
    state = reduceCommandMenu(state, { kind: "down" })
    state = reduceCommandMenu(state, { kind: "down" })
    state = reduceCommandMenu(state, { kind: "down" })
    expect(state.index).toBe(3)

    state = reduceCommandMenu(state, { kind: "enter" })
    expect(state.path).toEqual(["system"])
    // Dentro do submenu: rótulo claro à esquerda, segmento técnico à direita.
    expect(visibleItems(state).map(item => item.label)).toEqual([
      "Aparência",
      "Atalhos de teclado",
      "Diagnóstico do Harness"
    ])
    expect(visibleItems(state).map(item => item.detail)).toEqual([
      "theme",
      "keys",
      "doctor"
    ])

    state = reduceCommandMenu(state, { kind: "enter" })
    expect(state.path).toEqual(["system", "theme"])
    expect(visibleItems(state).map(item => item.id)).toEqual([
      "/system/theme/colors",
      "/system/theme/density"
    ])
  })

  it("filtra por Search e reinicia a seleção", () => {
    let state = open()
    state = reduceCommandMenu(state, { kind: "down" })
    state = reduceCommandMenu(state, { kind: "type", value: "agentes" })

    expect(state.index).toBe(0)
    expect(visibleItems(state).map(item => item.label)).toEqual(["Agentes"])
  })

  it("Esc volta um nível e depois fecha", () => {
    let state = open("modelos")
    state = reduceCommandMenu(state, { kind: "enter" })
    expect(state.path).toEqual(["modelos"])

    state = reduceCommandMenu(state, { kind: "escape" })
    expect(state.path).toEqual([])
    expect(state.open).toBe(true)

    state = reduceCommandMenu(state, { kind: "escape" })
    expect(state.open).toBe(false)
  })

  it("filtra listas de seleção e agrupa por subtítulos", () => {
    let state = descend(open(), ["/modelos", "/modelos/local-models", "/modelos/local-models/list"])
    expect(state.path).toEqual(["modelos", "local-models", "list"])
    expect(selectionGroups(state).map(group => group.title)).toEqual([
      "Modelos no PC",
      "Ollama · não quantizados",
      "Ollama · quantizados"
    ])

    state = reduceCommandMenu(state, { kind: "type", value: "IQ2" })
    expect(visibleItems(state).map(item => item.label)).toEqual(["qwen3-6b-iq2-local"])
    expect(selectionGroups(state).map(group => group.title)).toEqual(["Modelos no PC"])
  })

  it("mantém a opção de baixar modelo no topo de /modelos/local-models/pull", () => {
    let state = descend(open(), ["/modelos", "/modelos/local-models", "/modelos/local-models/pull"])

    expect(visibleItems(state)[0]).toMatchObject({
      id: "pull-local-model",
      label: "Baixar novo modelo (ollama pull)",
      detail: "pull"
    })

    state = reduceCommandMenu(state, { kind: "localAddType", value: "qwen3:8b" })
    state = reduceCommandMenu(state, { kind: "enter" })
    expect(state.localAddPath).toBe("qwen3:8b")
    expect(state.localAddBrowse).toBe(true)
  })

  it("seleciona provedor e modelo apenas no estado visual", () => {
    let state = descend(open(), ["/modelos", "/modelos/providers", "/modelos/providers/list"])
    state = reduceCommandMenu(state, { kind: "down" })
    state = reduceCommandMenu(state, { kind: "enter" })
    expect(state.provider).toBe("NVIDIA")
    expect(state.model).toBe(initialCommandMenuState.model)

    state = descend(open(), ["/modelos", "/modelos/local-models", "/modelos/local-models/list"])
    state = reduceCommandMenu(state, { kind: "type", value: "IQ2" })
    state = reduceCommandMenu(state, { kind: "enter" })
    expect(state.model).toBe("qwen3-6b-iq2-local")
  })

  it("troca o agente ativo e marca o estado na raiz", () => {
    let state = descend(open(), ["/agents", "/agents/switch"])
    state = reduceCommandMenu(state, { kind: "down" })
    state = reduceCommandMenu(state, { kind: "enter" })
    expect(state.agent).toBe("build")
    expect(state.open).toBe(false)

    const root = open("", { ...initialCommandMenuState, agent: state.agent })
    expect(visibleItems(root)[1].detail).toBe("[build]")
  })

  it("mostra os rótulos claros e o caminho atual no cabeçalho dos submenus", () => {
    const expected: Record<string, readonly (readonly [string, string])[]> = {
      "/agents": [
        ["Trocar agente ativo", "switch"],
        ["Subagentes", "subagents"],
        ["Comportamento & Regras", "rules"]
      ],
      "/session": [
        ["Nova sessão", "new"],
        ["Retomar sessão salva", "resume"],
        ["Renomear sessão atual", "rename"],
        ["Limpar mensagens da conversa", "clear"],
        ["Inspecionar contexto e tokens", "context"]
      ],
      "/system": [
        ["Aparência", "theme"],
        ["Atalhos de teclado", "keys"],
        ["Diagnóstico do Harness", "doctor"]
      ],
      "/system/doctor": [
        ["Status do backend .NET 11", "backend"],
        ["Logs recentes / versão", "logs"]
      ]
    }

    for (const [command, children] of Object.entries(expected)) {
      const segments = command.slice(1).split("/")
      const path = segments.map(
        (_, index) => `/${segments.slice(0, index + 1).join("/")}`
      )
      const state = descend(open(), path)

      expect(menuHeaderLabel(state)).toBe(`${command} · ${children.length} item(ns)`)
      expect(visibleItems(state).map(item => item.label)).toEqual(
        children.map(([label]) => label)
      )
      expect(visibleItems(state).map(item => item.detail)).toEqual(
        children.map(([, segment]) => segment)
      )
    }
  })

  it("entrega as ações de sessão ao controlador e fecha o menu", () => {
    const expected = [
      ["/session/resume", COMMANDS.sessionActions.open],
      ["/session/new", COMMANDS.sessionActions.new],
      ["/session/rename", COMMANDS.sessionActions.rename],
      ["/session/clear", COMMANDS.sessionActions.clear]
    ] as const
    const parent = descend(open(), ["/session"])

    for (const [command, action] of expected) {
      const state = select(parent, command)

      expect(state.open).toBe(false)
      expect(state.pendingSessionAction).toBe(action)
    }
  })

  it("define o modelo como padrão e encerra pelo menu Sair", () => {
    const defaultModel = select(descend(open(), ["/modelos", "/modelos/model"]), "/modelos/model/default")
    expect(defaultModel.open).toBe(false)
    expect(defaultModel.pendingSessionAction).toBe(COMMANDS.sessionActions.modelDefault)

    const quit = select(descend(open(), ["/exit"]), "/exit/quit")
    expect(quit.open).toBe(false)
    expect(quit.pendingSessionAction).toBe(COMMANDS.sessionActions.quit)
  })

  it("mantém o contexto como painel visual, sem ação de sessão", () => {
    const state = descend(open(), ["/session", "/session/context"])

    expect(state.path).toEqual(["session", "context"])
    expect(state.open).toBe(true)
    expect(state.pendingSessionAction).toBeUndefined()

    const closed = reduceCommandMenu(state, { kind: "enter" })
    expect(closed.open).toBe(false)
    expect(closed.pendingSessionAction).toBeUndefined()
  })

  it("abre o modelo ativo como painel de seleção e pede a lista ao controlador", () => {
    const state = descend(open(), ["/modelos", "/modelos/model", "/modelos/model/select"])

    expect(state.open).toBe(true)
    expect(state.path).toEqual(["modelos", "model", "select"])
    expect(state.pendingSessionAction).toBeUndefined()
    expect(state.pendingModelListRequest).toBe(true)
    expect(state.ollamaModelsLoading).toBe(true)
  })

  it("lista modelos do Ollama no SelectionPanel e entrega a troca ao controlador", () => {
    let state = descend(open(), ["/modelos", "/modelos/model", "/modelos/model/select"])
    state = reduceCommandMenu(state, { kind: "modelListRequestConsumed" })
    expect(state.pendingModelListRequest).toBe(false)

    state = reduceCommandMenu(state, {
      kind: "modelListLoaded",
      models: [
        { name: "llama3.2:3b", sizeBytes: 2_000_000_000, quantization: "Q8_0", active: false },
        { name: "qwen3:4b", sizeBytes: 2_600_000_000, quantization: "Q4_K_M", active: true }
      ],
      activeModel: "qwen3:4b"
    })

    expect(state.ollamaModelsLoading).toBe(false)
    expect(state.model).toBe("qwen3:4b")
    expect(selectionGroups(state).map(group => group.title)).toEqual([
      "Modelos instalados no Ollama"
    ])
    expect(visibleItems(state).map(item => [item.id, item.label, item.detail, item.active])).toEqual([
      ["llama3.2:3b", "llama3.2:3b", "2.0 GB · Q8_0", false],
      ["qwen3:4b", "qwen3:4b", "2.6 GB · Q4_K_M", true]
    ])

    state = reduceCommandMenu(state, { kind: "down" })
    state = reduceCommandMenu(state, { kind: "enter" })
    expect(state.open).toBe(false)
    expect(state.model).toBe("qwen3:4b")
    expect(state.pendingModelSwitch).toBe("qwen3:4b")
  })

  it("reporta falha ao consultar o Ollama sem perder o modelo ativo", () => {
    let state = descend(open(), ["/modelos", "/modelos/model", "/modelos/model/select"])
    state = reduceCommandMenu(state, {
      kind: "modelListFailed",
      message: "Ollama offline ou indisponivel. O modelo ativo foi mantido."
    })

    expect(state.ollamaModelsLoading).toBe(false)
    expect(state.ollamaModels).toEqual([])
    expect(state.ollamaModelsError).toBe(
      "Ollama offline ou indisponivel. O modelo ativo foi mantido."
    )
    expect(state.model).toBe(initialCommandMenuState.model)
  })
})