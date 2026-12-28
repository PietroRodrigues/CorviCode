// Sink de eventos da CLI: recebe as publicações do orquestrador (IEventSink)
// e as renderiza no console. Sink único do processo: tudo é in-process.
// Origem: mapeamento de EventTypes/payloads de Contracts.Protocol.
// Finalidade: ponte unidirecional Core -> terminal; falhas nunca sobem.
// Threading: o REPL aguarda o turno em await; os writes são serializados por lock.
// Rótulos: BeginTurn(modelo) habilita o rótulo do assistente ("corvi (modelo): ")
// e a animação "pensando..." com pontos, apagada no primeiro output visível.
using System.Threading;
using Contracts.Protocol;
using Core.Abstractions;
using Cst = Contracts.Constants.Constants;

namespace CorviCode.Cli;

public sealed class CliEventSink : IEventSink
{
    private readonly TextWriter _output;
    private readonly object _gate = new();
    private Timer? _thinkingTimer;
    private int _thinkingFrame;
    private bool _thinkingActive;
    private string? _turnModel;
    private bool _turnOutputStarted;

    public CliEventSink(TextWriter output) => _output = output;

    /// <summary>
    /// Trata um tool_request que exige decisão do usuário: lê a tecla,
    /// aplica turns.Decide e devolve o resultado. Null => negar por padrão.
    /// </summary>
    public Func<ToolRequest, bool>? ApprovalHandler { get; set; }

    /// <summary>
    /// Habilita a animação "pensando...". Quando o output está redirecionado
    /// (pipe/log), a CLI desliga: cada quadro poluiria o fluxo capturado.
    /// </summary>
    public bool AnimateThinking { get; set; } = true;

    /// <summary>
    /// Intervalo entre quadros da animação (injetável para testes; o padrão
    /// vem de Constants.Cli.ThinkingIntervalMs).
    /// </summary>
    public int ThinkingIntervalMilliseconds { get; set; } = Cst.Cli.ThinkingIntervalMs;

    /// <summary>
    /// Abre um turno: guarda o modelo ativo (para o rótulo do assistente)
    /// e inicia a animação "pensando..." até o primeiro output visível.
    /// </summary>
    public void BeginTurn(string? model)
    {
        lock (_gate)
        {
            _turnModel = model;
            _turnOutputStarted = false;
            _thinkingFrame = 0;
            _thinkingActive = AnimateThinking;
            if (_thinkingActive)
            {
                _thinkingTimer = new Timer(
                    _ => WriteThinkingFrame(),
                    null,
                    ThinkingIntervalMilliseconds,
                    ThinkingIntervalMilliseconds);
            }
        }
    }

    /// <summary>Fecha o turno: para a animação e zera o estado (idempotente).</summary>
    public void EndTurn()
    {
        lock (_gate)
        {
            StopThinkingLocked();
            _turnModel = null;
            _turnOutputStarted = false;
        }
    }

    public Task PublishAsync<T>(
        string type,
        T payload,
        string correlationId = "",
        CancellationToken cancellationToken = default)
    {
        try
        {
            Route(type, payload);
        }
        catch
        {
            // A CLI nunca derruba o orquestrador: evento malformado é descartado.
        }

        return Task.CompletedTask;
    }

    private void Route<T>(string type, T payload)
    {
        switch (type)
        {
            case EventTypes.StreamDelta when payload is StreamDelta delta:
                HandleDelta(delta);
                break;

            case EventTypes.ToolRequest when payload is ToolRequest request:
                HandleToolRequest(request);
                break;

            case EventTypes.ToolResult when payload is ToolResult result:
                StopThinking();
                StartTurnOutput();
                WriteLine(CliFormatter.ToolResultLine(result));
                break;

            case EventTypes.ErrorEvent when payload is ErrorInfo error:
                StopThinking();
                WriteLine(CliFormatter.ErrorLine(error.Code, error.Message));
                break;

            // SessionSnapshot/ContextMetrics/ModelSwitched: cobertos pelas
            // chamadas diretas do TurnService ou irrelevantes na v1.
        }
    }

    private void HandleDelta(StreamDelta delta)
    {
        if (delta.Final)
        {
            StopThinking();
            WriteLine(string.Empty);
            return;
        }

        if (delta.Text.Length == 0)
        {
            return;
        }

        StopThinking();
        StartTurnOutput();
        Write(delta.Text);
    }

    private void HandleToolRequest(ToolRequest request)
    {
        StopThinking();

        if (!request.RequiresDecision)
        {
            StartTurnOutput();
            WriteLine(CliFormatter.ToolRequestLine(request));
            return;
        }

        WriteLine(string.Empty);
        Write(CliFormatter.ApprovalPrompt(request));
        var approved = ApprovalHandler?.Invoke(request) ?? false;
        WriteLine(approved
            ? Cst.Cli.ApprovalAccepted
            : Cst.Cli.ApprovalDenied);
    }

    /// <summary>Escreve o rótulo do assistente uma única vez por turno.</summary>
    private void StartTurnOutput()
    {
        if (_turnOutputStarted)
        {
            return;
        }

        _turnOutputStarted = true;
        if (_turnModel is { } model)
        {
            Write(CliFormatter.AssistantLabel(model));
        }
    }

    private void WriteThinkingFrame()
    {
        lock (_gate)
        {
            if (!_thinkingActive)
            {
                return;
            }

            var frame = Cst.Cli.ThinkingFrames[
                _thinkingFrame % Cst.Cli.ThinkingFrames.Length];
            _thinkingFrame++;

            var text = string.Format(Cst.Cli.ThinkingTemplate, frame);
            _output.Write('\r');
            _output.Write(text.PadRight(Cst.Cli.ThinkingMaxLength));
            _output.Flush();
        }
    }

    private void StopThinking()
    {
        lock (_gate)
        {
            StopThinkingLocked();
        }
    }

    private void StopThinkingLocked()
    {
        if (!_thinkingActive)
        {
            return;
        }

        _thinkingActive = false;
        _thinkingTimer?.Dispose();
        _thinkingTimer = null;

        // Apaga o quadro atual e devolve o cursor ao início da linha.
        _output.Write('\r');
        _output.Write(new string(' ', Cst.Cli.ThinkingMaxLength));
        _output.Write('\r');
        _output.Flush();
    }

    private void Write(string text)
    {
        if (text.Length == 0)
        {
            return;
        }

        lock (_gate)
        {
            _output.Write(text);
            _output.Flush();
        }
    }

    private void WriteLine(string text)
    {
        lock (_gate)
        {
            _output.WriteLine(text);
            _output.Flush();
        }
    }
}