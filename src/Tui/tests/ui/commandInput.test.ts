import { describe, expect, it } from "bun:test"
import {
  commandInputChanged,
  commandInputEnter,
  commandInputEscape,
  menuKeyAction
} from "../../src/ui/commandInput"
import { initialCommandMenuState, visibleItems } from "../../src/ui/commandMenuState"

describe("campo de chat que controla o menu de comandos", () => {
  it("abre o menu ao digitar / e mantém o foco no valor do campo", () => {
    const result = commandInputChanged(initialCommandMenuState, "/")

    expect(result.value).toBe("/")
    expect(result.state.open).toBe(true)
    expect(result.state.path).toEqual([])
    expect(visibleItems(result.state).map(item => item.label)).toContain("Modelos & Provedores")
  })

  it("usa o texto depois da barra como filtro", () => {
    let result = commandInputChanged(initialCommandMenuState, "/")
    result = commandInputChanged(result.state, "/sistema")

    expect(result.state.query).toBe("sistema")
    expect(visibleItems(result.state).map(item => item.label)).toEqual(["Sistema"])
  })

  it("fecha o menu com Backspace quando o valor deixa de começar com /", () => {
    let result = commandInputChanged(initialCommandMenuState, "/modelos")

    result = commandInputChanged(result.state, "/modelo")
    expect(result.state.open).toBe(true)

    result = commandInputChanged(result.state, "")
    expect(result.state.open).toBe(false)
    expect(result.state.path).toEqual([])
    expect(result.state.query).toBe("")
    expect(result.value).toBe("")
  })

  it("Enter navega no menu sem gerar prompt e reinicia o filtro ao trocar de nível", () => {
    let result = commandInputChanged(initialCommandMenuState, "/modelos")
    result = commandInputEnter(result.state, "/modelos")

    expect(result.state.path).toEqual(["modelos"])
    expect(result.value).toBe("/")

    result = commandInputChanged(result.state, "/providers")
    expect(result.state.query).toBe("providers")

    result = commandInputEnter(result.state, "/providers")
    expect(result.state.path).toEqual(["modelos", "providers"])
    expect(result.value).toBe("/")
  })

  it("Enter em uma folha fecha o menu e limpa o campo", () => {
    let result = commandInputChanged(initialCommandMenuState, "/modelos")
    result = commandInputEnter(result.state, "/modelos")
    result = commandInputChanged(result.state, "/providers")
    result = commandInputEnter(result.state, "/providers")
    result = commandInputChanged(result.state, "/list")
    result = commandInputEnter(result.state, "/list")

    result = commandInputChanged(result.state, "/nvidia")
    result = commandInputEnter(result.state, "/nvidia")

    expect(result.state.open).toBe(false)
    expect(result.state.provider).toBe("NVIDIA")
    expect(result.value).toBe("")
  })

  it("Esc no menu volta um nível e devolve o campo para /", () => {
    let result = commandInputChanged(initialCommandMenuState, "/modelos")
    result = commandInputEnter(result.state, "/modelos")

    result = commandInputEscape(result.state, "/")

    expect(result.state.path).toEqual([])
    expect(result.state.open).toBe(true)
    expect(result.value).toBe("/")
  })

  it("mapeia as setas do menu para navegação, confirmação e volta", () => {
    expect(menuKeyAction("up")).toBe("up")
    expect(menuKeyAction("down")).toBe("down")
    expect(menuKeyAction("right")).toBe("enter")
    expect(menuKeyAction("left")).toBe("escape")
    expect(menuKeyAction("enter")).toBeUndefined()
    expect(menuKeyAction("c")).toBeUndefined()
  })

  it("não mexe no estado quando o campo não é um comando", () => {
    const result = commandInputChanged(initialCommandMenuState, "olá")

    expect(result.state).toBe(initialCommandMenuState)
    expect(result.value).toBe("olá")
  })
})


