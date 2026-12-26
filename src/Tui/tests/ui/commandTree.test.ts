import { describe, expect, it } from "bun:test"
import {
  childrenOf,
  filterCommands,
  moveSelection,
  pathLabel,
  resolveNode,
  ROOT_COMMANDS
} from "../../src/ui/commandCatalog"

describe("árvore do menu CorviCode em português", () => {
  it("define os cinco grupos raiz e seus subcomandos", () => {
    expect(ROOT_COMMANDS.map(node => node.command)).toEqual([
      "/modelos",
      "/agents",
      "/session",
      "/system",
      "/exit"
    ])

    const expected: Record<string, readonly string[]> = {
      "/modelos": [
        "/modelos/model",
        "/modelos/providers",
        "/modelos/local-models"
      ],
      "/modelos/model": [
        "/modelos/model/select",
        "/modelos/model/params",
        "/modelos/model/default"
      ],
      "/modelos/providers": [
        "/modelos/providers/list",
        "/modelos/providers/connect",
        "/modelos/providers/status"
      ],
      "/modelos/local-models": [
        "/modelos/local-models/list",
        "/modelos/local-models/pull",
        "/modelos/local-models/endpoint"
      ],
      "/agents": ["/agents/switch", "/agents/subagents", "/agents/rules"],
      "/agents/rules": [
        "/agents/rules/prompt",
        "/agents/rules/permissions",
        "/agents/rules/steps"
      ],
      "/session": [
        "/session/new",
        "/session/resume",
        "/session/rename",
        "/session/clear",
        "/session/context"
      ],
      "/system": ["/system/theme", "/system/keys", "/system/doctor"],
      "/system/theme": ["/system/theme/colors", "/system/theme/density"],
      "/system/keys": ["/system/keys/help"],
      "/system/doctor": ["/system/doctor/backend", "/system/doctor/logs"],
      "/exit": ["/exit/quit"]
    }

    const walk = (path: readonly string[]) => {
      const node = resolveNode(path)!
      const children = childrenOf(node)
      if (node.command in expected) {
        expect(children.map(child => child.command)).toEqual([
          ...expected[node.command]
        ])
        for (const child of children) walk([...path, child.segment])
      } else {
        expect(children).toEqual([])
      }
    }
    for (const node of ROOT_COMMANDS) walk([node.segment])
  })

  it("usa rótulos claros à esquerda e segmentos técnicos como comando", () => {
    expect(resolveNode(["modelos"])?.description).toBe("Modelos & Provedores")
    expect(resolveNode(["modelos", "model"])?.segment).toBe("model")
    expect(resolveNode(["modelos", "model", "select"])?.description).toBe(
      "Selecionar modelo (/api/tags)"
    )
    expect(resolveNode(["agents", "switch"])?.source).toBe("agents")
    expect(resolveNode(["agents", "subagents"])?.source).toBe("subagents")
    expect(resolveNode(["session", "resume"])?.action).toBe("open")
    expect(resolveNode(["exit", "quit"])?.action).toBe("quit")
    expect(resolveNode(["system", "doctor", "backend"])?.source).toBe(
      "systemHealth"
    )
  })

  it("mantém o caminho legível no cabeçalho", () => {
    expect(pathLabel([])).toBe("/")
    expect(pathLabel(["modelos", "model"])).toBe("/modelos/model")
    expect(pathLabel(["modelos", "local-models", "pull"])).toBe(
      "/modelos/local-models/pull"
    )
  })

  it("filtra por comando ou descrição", () => {
    expect(filterCommands("agentes").map(node => node.command)).toEqual([
      "/agents"
    ])
    expect(filterCommands("sistema").map(node => node.command)).toEqual([
      "/system"
    ])
    // A busca cobre apenas a raiz; subcomandos ficam um nível abaixo.
    expect(filterCommands("permissões")).toEqual([])
    expect(filterCommands("")).toHaveLength(ROOT_COMMANDS.length)
    expect(filterCommands("nada")).toEqual([])
  })

  it("navegação circular permanece estável", () => {
    expect(moveSelection(0, 3, -1)).toBe(2)
    expect(moveSelection(2, 3, 1)).toBe(0)
    expect(moveSelection(0, 0, 1)).toBe(0)
  })
})