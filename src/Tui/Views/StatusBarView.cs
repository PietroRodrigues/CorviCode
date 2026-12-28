// Rodapé: sessão/contexto + atalhos (2 linhas).
// Origem: StatusBar.tsx da TUI OpenTUI.
// Finalidade: status compacto; dados vêm de SessionState.
using CorviCode.Tui.State;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;
using Cst = Contracts.Constants.Constants;

namespace CorviCode.Tui.Views;

public sealed class StatusBarView : View
{
    private readonly Label _contextLine = new()
    {
        X = Pos.Absolute(0),
        Y = Pos.Absolute(0),
        Width = Dim.Fill(),
        Height = Dim.Absolute(1)
    };

    private readonly Label _shortcutsLine = new()
    {
        X = Pos.Absolute(0),
        Y = Pos.Absolute(1),
        Width = Dim.Fill(),
        Height = Dim.Absolute(1)
    };

    public StatusBarView()
    {
        CanFocus = false;
        Theme.Apply(this);
        Theme.Apply(_contextLine);
        Theme.Apply(_shortcutsLine);
        _shortcutsLine.Text = Cst.TuiText.StatusShortcuts;
        Add(_contextLine, _shortcutsLine);
    }

    /// <summary>
    /// Atualiza as duas linhas do rodapé.
    /// </summary>
    /// <param name="state">Estado corrente da sessão ativa.</param>
    /// <param name="activeTabLabel">Rótulo da aba ativa (ou vazio para usar cwd/id).</param>
    /// <param name="environmentLabel">
    /// Rótulo de ambiente (BT-07: cwd · git · ADM). Quando vazio, a linha 1
    /// mantém o comportamento sem rótulo (sessão · ctx%).
    /// </param>
    /// <param name="notice">
    /// Notice temporário (ex.: "Copiado!", "Turno cancelado") exibido à
    /// esquerda dos atalhos; o timer de expiração (1800 ms) é do App (RF-15).
    /// </param>
    public void Update(
        SessionState state,
        string activeTabLabel,
        string environmentLabel = "",
        string notice = "")
    {
        var approvalHint = state.PendingToolRequest is { RequiresDecision: true } pending
            ? string.Format(Cst.TuiText.ApprovalHintTemplate, pending.Name)
            : string.Empty;

        var noticePart = string.IsNullOrWhiteSpace(notice)
            ? string.Empty
            : Cst.TuiText.Separator + notice;

        if (!string.IsNullOrWhiteSpace(environmentLabel))
        {
            // Contrato antigo (§2.1 do docs/BacklogTUI.md): linha 1 = ambiente
            // (accent); linha 2 = contexto + notice + atalhos.
            _contextLine.Text = $" {environmentLabel}";
            Theme.ApplyAccent(_contextLine);

            var left = $"ctx {state.Context.Percent}%{approvalHint}{noticePart}";
            _shortcutsLine.Text = left + Cst.TuiText.Separator + Cst.TuiText.StatusShortcuts;
            return;
        }

        // Fallback (sem provider de ambiente): sessão · ctx% + hint de aprovação.
        var session = !string.IsNullOrWhiteSpace(activeTabLabel)
            ? activeTabLabel
            : (!string.IsNullOrWhiteSpace(state.Session.Cwd) && state.Session.Cwd != Cst.TuiText.Ellipsis
                ? state.Session.Cwd
                : state.Session.SessionId);

        var text = string.Format(Cst.TuiText.StatusContextTemplate, session, state.Context.Percent);
        text += approvalHint + noticePart;

        Theme.Apply(_contextLine);
        _contextLine.Text = text;
        _shortcutsLine.Text = Cst.TuiText.StatusShortcuts;
    }
}
