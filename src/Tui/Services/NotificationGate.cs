// Geração monotônica de notificações (FIX_TUI_MENU_CONT P2 — ToastView).
// Finalidade: cada notificação abre uma geração exclusiva; o callback de
// expiração captura a sua geração e só oculta o toast enquanto ela for a
// corrente — um callback antigo (notificação substituída antes de expirar)
// nunca oculta nem interfere em uma notificação mais nova.
// Observação: Services/ é puro — sem Terminal.Gui (guardrail RNF-04/§10.1).
namespace CorviCode.Tui.Services;

public sealed class NotificationGate
{
    private int _generation;

    /// <summary>
    /// Abre uma geração nova para a notificação atual e devolve o
    /// identificador capturado pelo callback de expiração.
    /// </summary>
    public int Open() => Interlocked.Increment(ref _generation);

    /// <summary>
    /// A geração capturada ainda é a corrente? False quando uma notificação
    /// mais nova substituiu a anterior (o callback antigo deve se abster).
    /// </summary>
    public bool IsCurrent(int generation) =>
        generation == Volatile.Read(ref _generation);
}