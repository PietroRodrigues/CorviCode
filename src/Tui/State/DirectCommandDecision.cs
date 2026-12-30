// Decisão pura dos comandos slash diretos da TUI (FIX_TUI_MENU_CONT P1).
// Finalidade: com o menu aberto, Enter/→ sobre um comando direto reconhecido
// (/sair, /exit, /clear, /help, /model[, <arg>]) o EXECUTA em vez de
// confirmar o item destacado do menu; qualquer outro texto após "/" é
// pesquisa normal na árvore de comandos. Daí a classificação explícita —
// TryRunSlashCommand não pode ser chamado indiscriminadamente para todo
// texto iniciado por "/" (transformaria a pesquisa em "comando
// desconhecido" e tornaria MenuEnter inalcançável).
// Paridade: os comandos reconhecidos aqui são exatamente os que
// TryRunSlashCommand executa (contrato compartilhado com a CLI em
// Constants.Cli/TuiText) — mudanças em um lado exigem o outro.
// Observação: State/ é puro — sem Terminal.Gui (guardrail RNF-04/§10.1).
using Cst = Contracts.Constants.Constants;

namespace CorviCode.Tui.State;

/// <summary>O que Enter/→ deve fazer com o texto do campo no menu aberto.</summary>
public enum DirectCommandResult
{
    /// <summary>Comando direto reconhecido: fechar o painel e executá-lo.</summary>
    RunDirectCommand,

    /// <summary>
    /// Pesquisa normal: confirmar o item destacado (descer/executar a
    /// pendência) — sem processamento duplo com o comando.
    /// </summary>
    ConfirmMenuItem
}

public static class DirectCommandDecision
{
    /// <summary>
    /// Classifica o texto do campo no contexto atual do menu. Na lista de
    /// modelos (modo de seleção integrado) o Enter pertence ao fluxo de
    /// seleção — a pesquisa filtra modelos e comandos diretos não são
    /// reconhecidos lá.
    /// </summary>
    public static DirectCommandResult Evaluate(string text, CommandMenuState state)
    {
        if (state.Models.InModelList)
        {
            return DirectCommandResult.ConfirmMenuItem;
        }

        return IsRecognized(text)
            ? DirectCommandResult.RunDirectCommand
            : DirectCommandResult.ConfirmMenuItem;
    }

    /// <summary>
    /// Identificação explícita dos comandos diretos reconhecidos pela TUI:
    /// /sair, /exit, /clear, /help, /model (abre a lista integrada) e
    /// /model &lt;nome|número&gt; (troca direta). Comparação tolerante a
    /// caixa (paridade com TryRunSlashCommand).
    /// </summary>
    public static bool IsRecognized(string text)
    {
        var trimmed = text.Trim();

        return trimmed.Equals(Cst.Cli.SlashSair, StringComparison.OrdinalIgnoreCase) ||
               trimmed.Equals(Cst.Cli.SlashExit, StringComparison.OrdinalIgnoreCase) ||
               trimmed.Equals(Cst.Cli.SlashClear, StringComparison.OrdinalIgnoreCase) ||
               trimmed.Equals(Cst.TuiText.ModelCommand, StringComparison.OrdinalIgnoreCase) ||
               trimmed.Equals(Cst.Cli.SlashHelp, StringComparison.OrdinalIgnoreCase) ||
               trimmed.StartsWith(
                   Cst.TuiText.ModelCommand + " ", StringComparison.OrdinalIgnoreCase);
    }
}