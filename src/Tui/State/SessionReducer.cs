// Redutor puro da sessão, equivalente a src/Tui/src/state/reducers.ts.
// Origem: redutor puro da TUI OpenTUI (sem Solid, sem transporte, sem UI).
// Finalidade: receber ações e devolver um novo SessionState imutável.
using System.Globalization;
using Cst = Contracts.Constants.Constants;

namespace CorviCode.Tui.State;

public static class SessionReducer
{
    public static SessionState Reduce(SessionState state, SessionAction action) => action switch
    {
        SubmitAction submit => Submit(state, submit),
        StreamDeltaAction delta => AppendDelta(state, delta),
        StreamFinalAction final => Finish(state, final),
        CancelAction cancel => Cancel(state, cancel.CorrelationId),
        DecisionAction decision => Decide(state, decision),
        ClearAction => Clear(state),
        StatusAction status => state with { Status = status.Status },
        SystemAction system => state with
        {
            Messages = [.. state.Messages, NewMessage(ChatRole.System, system.Message)]
        },
        SnapshotAction snapshot => ApplySnapshot(state, snapshot),
        SessionInfoAction info => state with
        {
            Session = new SessionInfo(
                info.Model,
                info.Agent,
                info.SessionId,
                string.IsNullOrWhiteSpace(info.Cwd) ? state.Session.Cwd : info.Cwd,
                string.IsNullOrWhiteSpace(info.Branch) ? state.Session.Branch : info.Branch)
        },
        ContextAction context => state with
        {
            Context = new ContextUsage(
                context.Used,
                context.Limit,
                (int)Math.Round(context.Percent, MidpointRounding.AwayFromZero))
        },
        ToolRequestAction request => ToolRequested(state, request),
        ToolResultAction result => ToolFinished(state, result),
        ErrorAction error => Error(state, error),
        _ => state
    };

    private static SessionState Submit(SessionState state, SubmitAction action)
    {
        // Paridade com a TUI TS: turno em andamento ignora novos prompts.
        if (state.Busy)
        {
            return state;
        }

        var userMessage = NewMessage(ChatRole.User, action.Text);
        var assistant = new ChatMessage(
            AssistantId(action.CorrelationId),
            ChatRole.Assistant,
            string.Empty,
            Streaming: true);

        return state with
        {
            Messages = [.. state.Messages, userMessage, assistant],
            ActiveCorrelationId = action.CorrelationId,
            AwaitingDone = [.. state.AwaitingDone, action.CorrelationId],
            Cancelled = state.Cancelled.Where(id => id != action.CorrelationId).ToList(),
            PendingToolRequest = null,
            Status = Cst.TuiStatus.Thinking,
            TurnStartedAtTicks = action.StartedAtTicks > 0 ? action.StartedAtTicks : null,
            TurnStartTokens = state.Context.Used
        };
    }

    private static SessionState AppendDelta(SessionState state, StreamDeltaAction action)
    {
        if (state.ActiveCorrelationId != action.CorrelationId)
        {
            return state;
        }

        var id = AssistantId(action.CorrelationId);
        var messages = state.Messages
            .Select(message =>
                message.Id == id ? message.WithText(message.Text + action.Text) : message)
            .ToList();

        return state with { Messages = messages };
    }

    private static SessionState Finish(SessionState state, StreamFinalAction action)
    {
        var correlationId = action.CorrelationId;

        // Um final atrasado de turno já concluído não reabre bolha nem marcador.
        if (!state.IsAwaitingDone(correlationId))
        {
            return state;
        }

        // Correção 3 (FIX_TUI_Cont §5): a identidade do turno comanda a
        // limpeza. Bolha, AwaitingDone e o registro de Cancelled pertencem ao
        // próprio ciclo de vida da correlação finalizada e são sempre
        // tratados. Já PendingToolRequest, TurnStartedAtTicks e
        // TurnStartTokens pertencem ao turno ATIVO: a finalização atrasada de
        // um turno antigo (ex.: o final de A chegando depois do cancelamento,
        // com B já em execução e aprovação pendente) não pode apagá-los.
        var ownsActiveTurn = state.ActiveCorrelationId == correlationId;

        var id = AssistantId(correlationId);
        var cancelled = state.Cancelled.Contains(correlationId);

        // Métricas só quando os ticks registrados são atribuíveis a este
        // turno: ele próprio (ativo) ou nenhum turno ativo (ticks próprios ou
        // nulos → resumo zero). Com outro turno em execução, os ticks são do
        // turno novo e qualquer cálculo aqui seria falso.
        var metrics = ownsActiveTurn || state.ActiveCorrelationId is null
            ? ResponseMetrics(state, action.FinishedAtTicks)
            : null;

        var messages = state.Messages
            .Select(message =>
            {
                if (message.Id != id)
                {
                    return message;
                }

                var text = message.Text;
                if (cancelled)
                {
                    text = text.Length > 0
                        ? $"{text}{Cst.TuiText.NewLine}{Cst.TuiText.NewLine}{Cst.TuiStatus.CancelledMarker}"
                        : Cst.TuiStatus.CancelledMarker;
                }

                return message with { Streaming = false, Text = text, Metrics = metrics };
            })
            .ToList();

        var awaitingDone = state.AwaitingDone.Where(item => item != correlationId).ToList();
        var activeCorrelationId = ownsActiveTurn ? null : state.ActiveCorrelationId;
        var idle = activeCorrelationId is null && awaitingDone.Count == 0;

        return state with
        {
            Messages = messages,
            AwaitingDone = awaitingDone,
            ActiveCorrelationId = activeCorrelationId,
            Cancelled = state.Cancelled.Where(item => item != correlationId).ToList(),
            PendingToolRequest = ownsActiveTurn ? null : state.PendingToolRequest,
            TurnStartedAtTicks = ownsActiveTurn ? null : state.TurnStartedAtTicks,
            TurnStartTokens = ownsActiveTurn ? null : state.TurnStartTokens,
            // "Cancelado" fica no marcador da mensagem; o rodapé volta a "pronto".
            // Um erro que encerrou o turno continua visível até a próxima ação.
            Status = idle && state.Status != Cst.TuiStatus.Error
                ? Cst.TuiStatus.Ready
                : state.Status
        };
    }

    private static SessionState Cancel(SessionState state, string? correlationId)
    {
        var target = correlationId ?? state.ActiveCorrelationId;
        if (target is null)
        {
            return state;
        }

        var cancelled = state.Cancelled.Contains(target)
            ? state.Cancelled
            : [.. state.Cancelled, target];

        // Correção 3 (FIX_TUI_Cont §5): só o cancelamento do turno ATIVO limpa
        // a aprovação pendente e marca o status "cancelando". Cancelar um alvo
        // que não é o turno ativo (registro atrasado de um turno antigo) não
        // pode tocar nos dados de um turno mais recente; cancelamento
        // repetido de alvo já registrado é um evento duplicado (no-op).
        if (state.ActiveCorrelationId != target)
        {
            return ReferenceEquals(cancelled, state.Cancelled)
                ? state
                : state with { Cancelled = cancelled };
        }

        return state with
        {
            ActiveCorrelationId = null,
            Cancelled = cancelled,
            PendingToolRequest = null,
            Status = Cst.TuiStatus.Cancelling
        };
    }

    private static SessionState Decide(SessionState state, DecisionAction action)
    {
        if (state.PendingToolRequest?.Id != action.ToolRequestId)
        {
            return state;
        }

        return state with
        {
            PendingToolRequest = null,
            Status = Cst.TuiStatus.ApprovalRegistered
        };
    }

    private static SessionState Clear(SessionState state) => state with
    {
        Messages = [],
        PendingToolRequest = null,
        Context = state.Context with { Used = 0, Percent = 0 },
        Status = Cst.TuiStatus.ContextCleared
    };

    private static SessionState ApplySnapshot(SessionState state, SnapshotAction action)
    {
        var snapshot = action.Snapshot;

        // O snapshot é autoritativo apenas quando a conversa local está vazia
        // (abertura/troca de sessão); durante um turno a view local prevalece,
        // preservando o marcador de cancelamento e as atividades de ferramenta.
        var messages = state.Messages.Count == 0
            ? FromSnapshot(snapshot)
            : state.Messages;

        var session = new SessionInfo(
            snapshot.Model,
            snapshot.Agent,
            snapshot.Id,
            snapshot.Cwd,
            snapshot.Branch);

        var context = new ContextUsage(
            snapshot.Context.Used,
            snapshot.Context.Limit,
            (int)Math.Round(snapshot.Context.Percent, MidpointRounding.AwayFromZero));

        var idle = !state.Busy && state.AwaitingDone.Count == 0;

        return state with
        {
            Messages = messages,
            Session = session,
            Context = context,
            Status = idle ? Cst.TuiStatus.Ready : state.Status,
            Initialized = true
        };
    }

    private static SessionState ToolRequested(SessionState state, ToolRequestAction action)
    {
        if (!state.IsAwaitingDone(action.CorrelationId))
        {
            return state;
        }

        var request = action.Request;
        var messages = new List<ChatMessage>(state.Messages)
        {
            new(
                $"tool-{Guid.NewGuid():D}",
                ChatRole.Tool,
                request.Input,
                Streaming: false,
                Name: request.Name)
        };

        return state with
        {
            Messages = messages,
            PendingToolRequest = request.RequiresDecision ? request : null,
            Status = request.RequiresDecision
                ? $"{Cst.TuiStatus.Approval}{Cst.TuiText.Separator}{request.Name}"
                : $"{Cst.TuiStatus.Tool}{Cst.TuiText.Separator}{request.Name}"
        };
    }

    private static SessionState ToolFinished(SessionState state, ToolResultAction action)
    {
        if (!state.IsAwaitingDone(action.CorrelationId))
        {
            return state;
        }

        var messages = new List<ChatMessage>(state.Messages)
        {
            new(
                $"tool-{Guid.NewGuid():D}",
                ChatRole.Tool,
                action.Text,
                Streaming: false,
                Name: action.Name,
                Ok: action.Ok)
        };

        var outcome = action.Ok ? Cst.TuiStatus.ToolDone : Cst.TuiStatus.ToolFailed;

        return state with
        {
            Messages = messages,
            PendingToolRequest = state.PendingToolRequest?.Id == action.ToolRequestId
                ? null
                : state.PendingToolRequest,
            Status = string.Join(
                Cst.TuiText.Space,
                Cst.TuiStatus.Tool,
                action.Name,
                outcome)
        };
    }

    private static SessionState Error(SessionState state, ErrorAction action)
    {
        // Correção 3 (FIX_TUI_Cont §5): a bolha de erro é sempre registrada
        // (histórico), mas o status "erro" só sobrescreve o estado quando não
        // há um turno mais recente em execução — um error_event atrasado de um
        // turno antigo não pode marcar "erro" na sessão de um turno novo.
        var stale = state.ActiveCorrelationId is { } active &&
                    active != action.CorrelationId;

        var withMessage = state with
        {
            Messages =
            [
                .. state.Messages,
                NewMessage(
                    ChatRole.System,
                    string.Format(Cst.TuiText.ErrorTemplate, action.Code, action.Message))
            ]
        };

        if (!stale)
        {
            withMessage = withMessage with { Status = Cst.TuiStatus.Error };
        }

        // Erro durante turno ativo encerra a bolha em streaming (paridade TS).
        return withMessage.IsAwaitingDone(action.CorrelationId)
            ? Finish(withMessage, new StreamFinalAction(action.CorrelationId))
            : withMessage;
    }

    /// <summary>Resumo local do turno: agente · modelo · duração · tok/s.</summary>
    private static string ResponseMetrics(SessionState state, long finishedAtTicks)
    {
        var agent = string.IsNullOrWhiteSpace(state.Session.Agent)
            ? Cst.TuiText.FallbackAgent
            : state.Session.Agent;
        var model = string.IsNullOrWhiteSpace(state.Session.Model)
            ? Cst.TuiText.FallbackModel
            : state.Session.Model;

        var elapsedMs = state.TurnStartedAtTicks is { } start && finishedAtTicks > start
            ? (finishedAtTicks - start) / TimeSpan.TicksPerMillisecond
            : 0;
        var duration = elapsedMs < 1000
            ? $"{elapsedMs}{Cst.TuiText.MillisecondsUnit}"
            : string.Format(
                CultureInfo.InvariantCulture,
                "{0:0.0}{1}",
                elapsedMs / 1000.0,
                Cst.TuiText.SecondsUnit);

        var tokens = state.TurnStartTokens is { } startTokens
            ? Math.Max(0, state.Context.Used - startTokens)
            : 0;
        var rate = elapsedMs > 0 && tokens > 0
            ? (tokens / (elapsedMs / 1000.0)).ToString("0.0", CultureInfo.InvariantCulture)
            : "0.0";

        return string.Join(
            Cst.TuiText.Separator,
            agent,
            model,
            duration,
            $"{rate} {Cst.TuiText.MetricsUnit}");
    }

    private static IReadOnlyList<ChatMessage> FromSnapshot(Contracts.Models.SessionSnapshot snapshot) =>
        [
            .. snapshot.Messages.Select((message, index) => new ChatMessage(
                $"snapshot-{index}-{message.Role}-{snapshot.Id}",
                MapRole(message.Role),
                message.Text))
        ];

    private static ChatRole MapRole(string role) => role switch
    {
        Cst.Roles.User => ChatRole.User,
        Cst.Roles.Assistant => ChatRole.Assistant,
        Cst.Roles.System => ChatRole.System,
        Cst.Roles.Tool => ChatRole.Tool,
        _ => ChatRole.System
    };

    private static ChatMessage NewMessage(ChatRole role, string text) =>
        new($"{role.ToString().ToLowerInvariant()}-{Guid.NewGuid():D}", role, text);

    private static string AssistantId(string correlationId) => $"assistant-{correlationId}";
}