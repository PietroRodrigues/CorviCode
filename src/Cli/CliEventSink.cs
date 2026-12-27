// Sink de eventos da CLI: recebe as publicações do orquestrador (IEventSink)
// e as renderiza no console. Sink único do processo: tudo é in-process.
// Origem: mapeamento de EventTypes/payloads de Contracts.Protocol.
// Finalidade: ponte unidirecional Core -> terminal; falhas nunca sobem.
// Threading: o REPL aguarda o turno em await; os writes são serializados por lock.
using Contracts.Protocol;
using Core.Abstractions;

namespace CorviCode.Cli;

public sealed class CliEventSink : IEventSink
{
    private readonly TextWriter _output;
    private readonly object _gate = new();

    public CliEventSink(TextWriter output) => _output = output;

    /// <summary>
    /// Trata um tool_request que exige decisão do usuário: lê a tecla,
    /// aplica turns.Decide e devolve o resultado. Null => negar por padrão.
    /// </summary>
    public Func<ToolRequest, bool>? ApprovalHandler { get; set; }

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
                Write(delta.Final ? Environment.NewLine : delta.Text);
                break;

            case EventTypes.ToolRequest when payload is ToolRequest request:
                HandleToolRequest(request);
                break;

            case EventTypes.ToolResult when payload is ToolResult result:
                WriteLine(CliFormatter.ToolResultLine(result));
                break;

            case EventTypes.ErrorEvent when payload is ErrorInfo error:
                WriteLine(CliFormatter.ErrorLine(error.Code, error.Message));
                break;

            // SessionSnapshot/ContextMetrics/ModelSwitched: cobertos pelas
            // chamadas diretas do CliTurnService ou irrelevantes na v1.
        }
    }

    private void HandleToolRequest(ToolRequest request)
    {
        if (!request.RequiresDecision)
        {
            WriteLine(CliFormatter.ToolRequestLine(request));
            return;
        }

        WriteLine(string.Empty);
        Write(CliFormatter.ApprovalPrompt(request));
        var approved = ApprovalHandler?.Invoke(request) ?? false;
        WriteLine(approved
            ? Contracts.Constants.Constants.Cli.ApprovalAccepted
            : Contracts.Constants.Constants.Cli.ApprovalDenied);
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