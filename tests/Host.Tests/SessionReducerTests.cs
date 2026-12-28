// Testes do redutor puro da sessão: mesmas semânticas do reducer da TUI
// OpenTUI (src/Tui/src/state/reducers.ts), sem UI nem transporte.
using Contracts.Models;
using CorviCode.Tui.State;
using Cst = Contracts.Constants.Constants;
using Xunit;

namespace Host.Tests;

public class SessionReducerTests
{
    private static SessionState Busy(string correlationId = "turn-1") =>
        SessionReducer.Reduce(
            SessionState.Initial,
            new SubmitAction(correlationId, "olá"));

    [Fact]
    public void Submit_CriaBolhaUsuarioEAssistenteEMarcaAtivo()
    {
        var state = Busy();

        Assert.Equal(2, state.Messages.Count);
        Assert.Equal(ChatRole.User, state.Messages[0].Role);
        Assert.Equal("olá", state.Messages[0].Text);
        Assert.Equal(ChatRole.Assistant, state.Messages[1].Role);
        Assert.True(state.Messages[1].Streaming);
        Assert.Equal("turn-1", state.ActiveCorrelationId);
        Assert.Contains("turn-1", state.AwaitingDone);
        Assert.Equal(Cst.TuiStatus.Thinking, state.Status);
    }

    [Fact]
    public void Submit_QuandoOcupado_IgnoraPrompt()
    {
        var busy = Busy();
        var next = SessionReducer.Reduce(busy, new SubmitAction("turn-2", "outro"));

        Assert.Same(busy, next);
    }

    [Fact]
    public void StreamDelta_ApendeApenasNaBolhaAtiva()
    {
        var withDelta = SessionReducer.Reduce(
            Busy(), new StreamDeltaAction("turn-1", "mundo"));

        Assert.Equal("mundo", withDelta.Messages[^1].Text);

        var estranho = SessionReducer.Reduce(
            withDelta, new StreamDeltaAction("outra-correlacao", "?"));

        Assert.Same(withDelta, estranho);
    }

    [Fact]
    public void StreamFinal_ConcluiBolhaEVoltaParaPronto()
    {
        var streaming = SessionReducer.Reduce(
            Busy(), new StreamDeltaAction("turn-1", "resposta"));
        var done = SessionReducer.Reduce(streaming, new StreamFinalAction("turn-1"));

        Assert.False(done.Messages[^1].Streaming);
        Assert.Equal("resposta", done.Messages[^1].Text);
        Assert.Null(done.ActiveCorrelationId);
        Assert.Empty(done.AwaitingDone);
        Assert.Equal(Cst.TuiStatus.Ready, done.Status);
    }

    [Fact]
    public void StreamFinal_AnexaResumoDeMetricasDoTurno()
    {
        var started = DateTimeOffset.UtcNow.UtcTicks;
        var initial = SessionState.Initial with
        {
            Context = new CorviCode.Tui.State.ContextUsage(100, 1000, 10),
            Session = new CorviCode.Tui.State.SessionInfo("qwen3:4b", "geral", "s1", "cwd", "main")
        };
        var submitted = SessionReducer.Reduce(
            initial,
            new SubmitAction("turn-1", "olá", started));
        var withContext = SessionReducer.Reduce(
            submitted, new ContextAction(160, 1000, 16));

        var done = SessionReducer.Reduce(
            withContext,
            new StreamFinalAction("turn-1", started + TimeSpan.TicksPerSecond * 2));

        var metrics = done.Messages[^1].Metrics;
        Assert.NotNull(metrics);
        Assert.Contains("geral", metrics);
        Assert.Contains("qwen3:4b", metrics);
        Assert.Contains("2.0s", metrics);
        Assert.Contains("30.0 " + Cst.TuiText.MetricsUnit, metrics);

        // O resumo não sobrevive ao turno seguinte: cada turno mede o próprio.
        Assert.Null(done.TurnStartedAtTicks);
        Assert.Null(done.TurnStartTokens);
    }

    [Fact]
    public void StreamFinal_SemTempoInformado_UsaResumoZero()
    {
        var done = SessionReducer.Reduce(Busy(), new StreamFinalAction("turn-1"));

        Assert.Contains("0ms", done.Messages[^1].Metrics);
        Assert.Contains($"0.0 {Cst.TuiText.MetricsUnit}", done.Messages[^1].Metrics);
    }

    [Fact]
    public void StreamFinal_AposCancelado_AcrescentaMarcador()
    {
        var streaming = SessionReducer.Reduce(
            Busy(), new StreamDeltaAction("turn-1", "parcial"));
        var cancelled = SessionReducer.Reduce(streaming, new CancelAction("turn-1"));
        var done = SessionReducer.Reduce(cancelled, new StreamFinalAction("turn-1"));

        Assert.Contains("turn-1", cancelled.Cancelled);
        Assert.Equal(Cst.TuiStatus.Cancelling, cancelled.Status);
        Assert.EndsWith(Cst.TuiStatus.CancelledMarker, done.Messages[^1].Text);
        Assert.DoesNotContain("turn-1", done.Cancelled);
    }

    [Fact]
    public void StreamFinal_VazioAposCancelado_FicaSomenteMarcador()
    {
        var cancelled = SessionReducer.Reduce(Busy(), new CancelAction("turn-1"));
        var done = SessionReducer.Reduce(cancelled, new StreamFinalAction("turn-1"));

        Assert.Equal(Cst.TuiStatus.CancelledMarker, done.Messages[^1].Text);
    }

    [Fact]
    public void StreamFinal_Atrasado_EstagioConcluido_Ignorado()
    {
        var done = SessionReducer.Reduce(Busy(), new StreamFinalAction("turn-1"));
        var again = SessionReducer.Reduce(done, new StreamFinalAction("turn-1"));

        Assert.Same(done, again);
    }

    [Fact]
    public void Cancel_SemAlvoEMarcadorNaoAlteraEstado()
    {
        var idle = SessionState.Initial;
        var next = SessionReducer.Reduce(idle, new CancelAction(null));

        Assert.Same(idle, next);
    }

    [Fact]
    public void Clear_LimpaMensagensEZeraContexto()
    {
        var busy = SessionReducer.Reduce(
            Busy(), new StreamDeltaAction("turn-1", "texto"));
        var cleared = SessionReducer.Reduce(busy, new ClearAction());

        Assert.Empty(cleared.Messages);
        Assert.Equal(0, cleared.Context.Used);
        Assert.Equal(0, cleared.Context.Percent);
        Assert.Equal(Cst.TuiStatus.ContextCleared, cleared.Status);
    }

    [Fact]
    public void Snapshot_ComConversaVazia_SubstituiMensagensEMapeiaPapeis()
    {
        var snapshot = new SessionSnapshot(
            "sessao-1",
            "modelo-x",
            "geral",
            "cwd",
            "main",
            [
                LegacySessionMessage.Create(Cst.Roles.User, "pergunta"),
                LegacySessionMessage.Create(Cst.Roles.Assistant, "resposta"),
                LegacySessionMessage.Create(Cst.Roles.System, "aviso"),
                LegacySessionMessage.Create(Cst.Roles.Tool, "read_file: ok")
            ],
            new Contracts.Models.ContextUsage(100, 1000, 10),
            DateTimeOffset.UtcNow.ToString(Cst.Formats.TimestampRoundtrip));

        var state = SessionReducer.Reduce(
            SessionState.Initial, new SnapshotAction(snapshot));

        Assert.Equal(4, state.Messages.Count);
        Assert.Equal(ChatRole.User, state.Messages[0].Role);
        Assert.Equal(ChatRole.Assistant, state.Messages[1].Role);
        Assert.Equal(ChatRole.System, state.Messages[2].Role);
        Assert.Equal(ChatRole.Tool, state.Messages[3].Role);
        Assert.Equal("modelo-x", state.Session.Model);
        Assert.Equal("sessao-1", state.Session.SessionId);
        Assert.Equal("main", state.Session.Branch);
        Assert.Equal(10, state.Context.Percent);
        Assert.Equal(Cst.TuiStatus.Ready, state.Status);
    }

    [Fact]
    public void Snapshot_ComConversaPreenchida_MantemMensagensLocais()
    {
        var streaming = SessionReducer.Reduce(
            Busy(), new StreamDeltaAction("turn-1", "parcial"));
        var snapshot = new SessionSnapshot(
            streaming.Session.SessionId,
            "modelo-x",
            "geral",
            "cwd",
            "main",
            [LegacySessionMessage.Create(Cst.Roles.User, "outra")],
            new Contracts.Models.ContextUsage(1, 2, 3),
            string.Empty);

        var state = SessionReducer.Reduce(streaming, new SnapshotAction(snapshot));

        // Mensagens locais preservadas (marcadores/atividades), metadados atualizam.
        Assert.Equal(2, state.Messages.Count);
        Assert.Equal("parcial", state.Messages[^1].Text);
        Assert.Equal("modelo-x", state.Session.Model);
    }

    [Fact]
    public void Context_ArredondaPercentualDouble()
    {
        var state = SessionReducer.Reduce(
            SessionState.Initial, new ContextAction(150, 1000, 14.6));

        Assert.Equal(150, state.Context.Used);
        Assert.Equal(1000, state.Context.Limit);
        Assert.Equal(15, state.Context.Percent);
    }

    [Fact]
    public void ToolRequest_ComDecisao_MarcaPendenteEAtividade()
    {
        var pending = new PendingToolRequest("req-1", "read_file", "{}", RequiresDecision: true);
        var state = SessionReducer.Reduce(
            Busy(), new ToolRequestAction("turn-1", pending));

        Assert.Equal("req-1", state.PendingToolRequest?.Id);
        Assert.Equal(3, state.Messages.Count);
        Assert.Equal(ChatRole.Tool, state.Messages[^1].Role);
        Assert.Equal("read_file", state.Messages[^1].Name);
        Assert.Contains(Cst.TuiStatus.Approval, state.Status);
    }

    [Fact]
    public void ToolRequest_SemDecisao_NaoMarcaPendente()
    {
        var state = SessionReducer.Reduce(
            Busy(), new ToolRequestAction("turn-1", new PendingToolRequest(
                "req-1", "read_file", "{}", RequiresDecision: false)));

        Assert.Null(state.PendingToolRequest);
        Assert.Contains(Cst.TuiStatus.Tool, state.Status);
    }

    [Fact]
    public void ToolRequest_ForaDoTurnoAtivo_Ignorado()
    {
        var idle = SessionState.Initial;
        var state = SessionReducer.Reduce(
            idle, new ToolRequestAction("turn-1", new PendingToolRequest(
                "req-1", "read_file", "{}", true)));

        Assert.Same(idle, state);
    }

    [Fact]
    public void ToolResult_LimpaPendenteEAnexaAtividade()
    {
        var busy = SessionReducer.Reduce(
            Busy(), new ToolRequestAction("turn-1", new PendingToolRequest(
                "req-1", "read_file", "{}", true)));
        var state = SessionReducer.Reduce(
            busy, new ToolResultAction("turn-1", "req-1", "read_file", Ok: true, "conteudo"));

        Assert.Null(state.PendingToolRequest);
        Assert.Equal(4, state.Messages.Count);
        Assert.Equal("conteudo", state.Messages[^1].Text);
        Assert.True(state.Messages[^1].Ok);
        Assert.Contains(Cst.TuiStatus.ToolDone, state.Status);
    }

    [Fact]
    public void ToolResult_Falho_MostraFalhou()
    {
        var busy = SessionReducer.Reduce(
            Busy(), new ToolRequestAction("turn-1", new PendingToolRequest(
                "req-1", "read_file", "{}", RequiresDecision: true)));
        var state = SessionReducer.Reduce(
            busy, new ToolResultAction("turn-1", "req-1", "read_file", Ok: false, "erro"));

        Assert.Contains(Cst.TuiStatus.ToolFailed, state.Status);
    }

    [Fact]
    public void Error_AdicionaMensagemEErroNoStatusEFinalizaTurno()
    {
        var streaming = SessionReducer.Reduce(
            Busy(), new StreamDeltaAction("turn-1", "parcial"));
        var state = SessionReducer.Reduce(
            streaming, new ErrorAction("turn-1", "llm_failure", "explodiu"));

        Assert.Equal(Cst.TuiStatus.Error, state.Status);
        Assert.Contains(state.Messages, message =>
            message.Role == ChatRole.System && message.Text.Contains("explodiu"));
        // Turno encerrado: bolha de streaming fechada (finalização automática).
        Assert.DoesNotContain(state.Messages, message => message.Streaming);
        Assert.Null(state.ActiveCorrelationId);
    }

    [Fact]
    public void Error_SemTurnoAtivo_ApenasRegistra()
    {
        var idle = SessionState.Initial;
        var state = SessionReducer.Reduce(
            idle, new ErrorAction(string.Empty, "session_failure", "falhou ao listar"));

        Assert.Equal(Cst.TuiStatus.Error, state.Status);
        Assert.Single(state.Messages);
    }

    [Fact]
    public void Decision_RegistraAprovacaoELimpaPendente()
    {
        var busy = SessionReducer.Reduce(
            Busy(), new ToolRequestAction("turn-1", new PendingToolRequest(
                "req-1", "read_file", "{}", true)));
        var state = SessionReducer.Reduce(busy, new DecisionAction("req-1"));

        Assert.Null(state.PendingToolRequest);
        Assert.Equal(Cst.TuiStatus.ApprovalRegistered, state.Status);
    }

    [Fact]
    public void Submit_NovoTurno_LimpaPendenciaAnterior()
    {
        var busy = SessionReducer.Reduce(
            Busy(), new ToolRequestAction("turn-1", new PendingToolRequest(
                "req-1", "read_file", "{}", true)));
        var finished = SessionReducer.Reduce(busy, new StreamFinalAction("turn-1"));
        var next = SessionReducer.Reduce(finished, new SubmitAction("turn-2", "de novo"));

        Assert.Null(next.PendingToolRequest);
        Assert.Equal("turn-2", next.ActiveCorrelationId);
    }

    [Fact]
    public void SessionInfo_SemearModeloEAgenteReais_SubstituiEllipsis()
    {
        // FIX_TUI: aba nova não pode exibir "…" no hint de modelo/agente.
        var state = SessionReducer.Reduce(
            SessionState.Initial,
            new SessionInfoAction("s1", "qwen2.5:3b", "geral", @"E:\work", "main"));

        Assert.Equal("qwen2.5:3b", state.Session.Model);
        Assert.Equal("geral", state.Session.Agent);
        Assert.Equal("s1", state.Session.SessionId);
        Assert.Equal(@"E:\work", state.Session.Cwd);
        Assert.Equal("main", state.Session.Branch);
        Assert.NotEqual(Cst.TuiText.Ellipsis, state.Session.Model);
        Assert.NotEqual(Cst.TuiText.Ellipsis, state.Session.Agent);
    }

    [Fact]
    public void Snapshot_MarcaSessaoCarregada_EStatusPronto()
    {
        // FIX_TUI: o status deve refletir o estado real — snapshot aplicado
        // marca a sessão como carregada (reativar a aba não reinsere
        // "carregando sessão…").
        Assert.False(SessionState.Initial.Initialized);

        var snapshot = SessionSnapshot.Create("s1", "qwen2.5:3b", "geral", "/w", "main");
        var state = SessionReducer.Reduce(SessionState.Initial, new SnapshotAction(snapshot));

        Assert.True(state.Initialized);
        Assert.Equal(Cst.TuiStatus.Ready, state.Status);
        Assert.Equal("qwen2.5:3b", state.Session.Model);
    }

    [Fact]
    public void SessionInfo_SemCwdEBranch_MantemOsExistentes()
    {
        var seeded = SessionReducer.Reduce(
            SessionState.Initial,
            new SessionInfoAction("s1", "modelo", "agente", @"E:\work", "main"));
        var after = SessionReducer.Reduce(seeded, new SessionInfoAction("s1", "novo", "outro"));

        Assert.Equal("novo", after.Session.Model);
        Assert.Equal("outro", after.Session.Agent);
        Assert.Equal(@"E:\work", after.Session.Cwd);
        Assert.Equal("main", after.Session.Branch);
    }
}