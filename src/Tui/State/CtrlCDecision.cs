// Decisão pura do Ctrl+C na TUI (tarefa RNF-07) — paridade 1:1 com
// ctrlC.ts da OpenTUI antiga (handleCtrlC/ctrlCAction).
// Port de git show 356cd89:src/Tui.TerminalGui/App/TerminalGuiApplication.cs
// (EvaluateCtrlC/CtrlCAction, extraídos para camada pura testável).
// Finalidade: screen > input > cancel > none; o Ctrl+C NUNCA encerra a TUI.
// Observação: State/ é puro — sem Terminal.Gui (guardrail RNF-04/§10.1).
namespace CorviCode.Tui.State;

/// <summary>Ação do Ctrl+C conforme o estado da frente.</summary>
public enum CtrlCAction
{
    /// <summary>Nada a fazer: avisa "Use /sair para encerrar".</summary>
    None,

    /// <summary>Copia a seleção (tela primeiro; senão, input).</summary>
    Copy,

    /// <summary>Cancela o turno ativo.</summary>
    Cancel
}

public static class CtrlCDecision
{
    /// <summary>
    /// Seleção de tela (chat) tem prioridade sobre a seleção do input;
    /// sem seleção, cancela se busy; senão, nada.
    /// </summary>
    public static CtrlCAction Evaluate(string? screenText, string? inputText, bool busy) =>
        !string.IsNullOrWhiteSpace(screenText) || !string.IsNullOrWhiteSpace(inputText)
            ? CtrlCAction.Copy
            : busy ? CtrlCAction.Cancel : CtrlCAction.None;
}