// Regressão da integridade de turno (FIX_TUI_Cont §5 e §7 cenários C/D):
// a identidade do turno comanda as transições do reducer — um evento de um
// turno antigo nunca modifica dados de um turno mais recente, sem ignorar o
// encerramento correto do ciclo de vida do próprio turno antigo.
// Testes puros e determinísticos (sem threads, sem timers, sem Task.Delay).
using CorviCode.Tui.State;
using Cst = Contracts.Constants.Constants;
using Xunit;

namespace Host.Tests;

public class TuiTurnIntegrityTests
{
    private static SessionState Busy(string correlationId = "turn-1") =>
        SessionReducer.Reduce(
            SessionState.Initial,
            new SubmitAction(correlationId, "olá"));

    // ---------------------------------------------------- cenário C (doc §7)

    [Fact]
    public void CenarioC_CancelamentoSeguidoDeNovoTurno_FinalAtrasadoDeANaoAfetaB()
    {
        // 1. Iniciar turno A.
        var startedA = DateTimeOffset.UtcNow.UtcTicks;
        var state = SessionReducer.Reduce(
            SessionState.Initial with { Context = new ContextUsage(100, 1000, 10) },
            new SubmitAction("A", "prompt A", startedA));

        // 2. Cancelar turno A.
        state = SessionReducer.Reduce(state, new CancelAction("A"));
        Assert.Null(state.ActiveCorrelationId);
        Assert.Contains("A", state.Cancelled);

        // 3. Iniciar turno B.
        var startedB = startedA + TimeSpan.TicksPerSecond;
        state = SessionReducer.Reduce(
            state with { Context = new ContextUsage(150, 1000, 15) },
            new SubmitAction("B", "prompt B", startedB));
        Assert.Equal("B", state.ActiveCorrelationId);

        // 4. Gerar uma aprovação de ferramenta para B.
        var pending = new PendingToolRequest("req-B", "edit_file", "{}", true);
        state = SessionReducer.Reduce(state, new ToolRequestAction("B", pending));
        Assert.Same(pending, state.PendingToolRequest);
        var statusComAprovacao = state.Status;

        // 5. Entregar o evento final atrasado de A.
        var finishedA = startedB + TimeSpan.TicksPerSecond / 2;
        var depois = SessionReducer.Reduce(state, new StreamFinalAction("A", finishedA));

        // 6. B continua ativo.
        Assert.Equal("B", depois.ActiveCorrelationId);
        Assert.True(depois.Busy);

        // 7. A aprovação de B permanece disponível.
        Assert.Same(pending, depois.PendingToolRequest);
        Assert.Equal(statusComAprovacao, depois.Status);

        // Métricas do turno B permanecem íntegras (não pertencem a A).
        Assert.Equal(startedB, depois.TurnStartedAtTicks);
        Assert.Equal(150, depois.TurnStartTokens);

        // O ciclo de vida PRÓPRIO de A foi encerrado corretamente: bolha
        // fechada com marcador de cancelamento (evento antigo não é ignorado).
        var bolhaA = depois.Messages.Single(m => m.Id == "assistant-A");
        Assert.False(bolhaA.Streaming);
        Assert.EndsWith(Cst.TuiStatus.CancelledMarker, bolhaA.Text, StringComparison.Ordinal);
        Assert.Null(bolhaA.Metrics); // ticks de B não podem gerar métrica falsa para A

        Assert.DoesNotContain("A", depois.AwaitingDone);
        Assert.Contains("B", depois.AwaitingDone);
        Assert.DoesNotContain("A", depois.Cancelled);

        // 8. Finalizar B.
        var finalB = SessionReducer.Reduce(depois, new StreamFinalAction("B", finishedA + 1));

        // 9. O estado final da sessão está consistente.
        Assert.Null(finalB.ActiveCorrelationId);
        Assert.Null(finalB.PendingToolRequest);
        Assert.Empty(finalB.AwaitingDone);
        Assert.Empty(finalB.Cancelled);
        Assert.Equal(Cst.TuiStatus.Ready, finalB.Status);
        var bolhaB = finalB.Messages.Single(m => m.Id == "assistant-B");
        Assert.False(bolhaB.Streaming);
        Assert.NotNull(bolhaB.Metrics);
    }

    // ---------------------------------------------------- cenário D (doc §7)

    [Fact]
    public void StreamDelta_Atrasado_DeTurnoAntigo_NaoTocaBolhaDoTurnoNovo()
    {
        var comA = SessionReducer.Reduce(
            Busy("A"), new StreamDeltaAction("A", "parcial A"));
        var cancelado = SessionReducer.Reduce(comA, new CancelAction("A"));
        var comB = SessionReducer.Reduce(
            cancelado, new SubmitAction("B", "prompt B"));
        var comDeltaB = SessionReducer.Reduce(
            comB, new StreamDeltaAction("B", "parcial B"));

        // Fragmento atrasado de A chega com B ativo: descarte sem efeito.
        var depois = SessionReducer.Reduce(
            comDeltaB, new StreamDeltaAction("A", "fantasma"));

        Assert.Same(comDeltaB, depois);
        Assert.Equal("parcial B", depois.Messages[^1].Text);
    }

    [Fact]
    public void StreamFinal_Duplicado_DeTurnoAntigoAposNovoTurno_NoOp()
    {
        var cancelado = SessionReducer.Reduce(Busy("A"), new CancelAction("A"));
        var comB = SessionReducer.Reduce(
            cancelado, new SubmitAction("B", "prompt B"));

        // Primeiro final de A: fecha o ciclo de vida próprio de A.
        var fechou = SessionReducer.Reduce(comB, new StreamFinalAction("A"));
        Assert.Equal("B", fechou.ActiveCorrelationId);
        Assert.DoesNotContain("A", fechou.AwaitingDone);

        // Final duplicado de A: evento já concluído — no-op observável.
        var duplicado = SessionReducer.Reduce(fechou, new StreamFinalAction("A"));
        Assert.Same(fechou, duplicado);
        Assert.Equal("B", duplicado.ActiveCorrelationId);
    }

    [Fact]
    public void Error_Atrasado_DeTurnoAntigo_RegistraHistoricoESemTocarTurnoNovo()
    {
        var cancelado = SessionReducer.Reduce(Busy("A"), new CancelAction("A"));
        var comB = SessionReducer.Reduce(
            cancelado, new SubmitAction("B", "prompt B"));
        var pending = new PendingToolRequest("req-B", "edit_file", "{}", true);
        var comAprovacao = SessionReducer.Reduce(
            comB, new ToolRequestAction("B", pending));

        // ErrorEvent atrasado de A com B ativo e aprovação pendente.
        var depois = SessionReducer.Reduce(
            comAprovacao, new ErrorAction("A", "llm_failure", "atrasado"));

        // Histórico preservado: a bolha de erro é registrada sempre.
        Assert.Contains(depois.Messages, message =>
            message.Role == ChatRole.System &&
            message.Text.Contains("atrasado", StringComparison.Ordinal));

        // O status de erro não sobrescreve o turno mais recente.
        Assert.Equal(comAprovacao.Status, depois.Status);

        // A aprovação de B permanece; A teve o próprio ciclo encerrado.
        Assert.Same(pending, depois.PendingToolRequest);
        Assert.Equal("B", depois.ActiveCorrelationId);
        var bolhaA = depois.Messages.Single(m => m.Id == "assistant-A");
        Assert.False(bolhaA.Streaming);
    }

    [Fact]
    public void Cancel_Repetido_NoOp()
    {
        var cancelado = SessionReducer.Reduce(Busy("A"), new CancelAction("A"));
        Assert.Equal(Cst.TuiStatus.Cancelling, cancelado.Status);

        // Cancel repetido do mesmo alvo já registrado: evento duplicado.
        var repetido = SessionReducer.Reduce(cancelado, new CancelAction("A"));
        Assert.Same(cancelado, repetido);
    }

    [Fact]
    public void Cancel_DeAlvoQueNaoEOTurnoAtivo_NaoTocaDadosDoTurnoNovo()
    {
        var cancelado = SessionReducer.Reduce(Busy("A"), new CancelAction("A"));
        var comB = SessionReducer.Reduce(
            cancelado, new SubmitAction("B", "prompt B"));
        var pending = new PendingToolRequest("req-B", "edit_file", "{}", true);
        var comAprovacao = SessionReducer.Reduce(
            comB, new ToolRequestAction("B", pending));

        // Cancelamento tardio apontando para A (já cancelado) com B ativo.
        var depois = SessionReducer.Reduce(comAprovacao, new CancelAction("A"));

        Assert.Equal("B", depois.ActiveCorrelationId);
        Assert.Same(pending, depois.PendingToolRequest);
        Assert.Equal(comAprovacao.Status, depois.Status);
    }
}