namespace Core.Abstractions;

public interface IMigrationRunner
{
    Task RunAsync(CancellationToken cancellationToken = default);
}
