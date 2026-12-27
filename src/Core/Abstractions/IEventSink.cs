// Canal de saída dos eventos do agente. A TUI implementa sobre o TuiEventSink (in-process).
namespace Core.Abstractions;

public interface IEventSink
{
    Task PublishAsync<T>(
        string type,
        T payload,
        string correlationId = "",
        CancellationToken cancellationToken = default);
}




