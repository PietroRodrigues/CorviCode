// Decisão pura das teclas de aprovação (BT-14) — paridade com a precedência
// absoluta de TuiController.onKey da OpenTUI: com tool_request pendente,
// y/Y aprova; n/N/Esc nega; essas teclas vencem sobre qualquer outro atalho.
// Finalidade: regra testável sem UI; o App (RF-15) a usa antes do HandleKey.
namespace CorviCode.Tui.State;

/// <summary>Decisão de tecla com aprovação pendente.</summary>
public enum ApprovalKeyResult
{
    /// <summary>Sem aprovação pendente ou tecla irrelevante: segue o fluxo normal.</summary>
    None,

    /// <summary>Aprovar a ferramenta (y/Y).</summary>
    Approve,

    /// <summary>Negar a ferramenta (n/N/Esc).</summary>
    Deny
}

public static class ApprovalDecision
{
    /// <summary>
    /// Avalia a tecla recebida pelo App. <paramref name="yKey"/> e
    /// <paramref name="nOrEscKey"/> já refletem o mapeamento de
    /// <c>Terminal.Gui.Input.Key</c> feito pela camada de orquestração.
    /// </summary>
    public static ApprovalKeyResult Evaluate(bool hasPending, bool yKey, bool nOrEscKey) =>
        !hasPending
            ? ApprovalKeyResult.None
            : yKey
                ? ApprovalKeyResult.Approve
                : nOrEscKey
                    ? ApprovalKeyResult.Deny
                    : ApprovalKeyResult.None;
}