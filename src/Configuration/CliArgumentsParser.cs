// Interpreta o modo de execução (supervisor da TUI ou migração);
// o restante dos argumentos segue para o host genérico.
namespace Harness.Configuration;

public enum CliMode
{
    /// <summary>Padrão: sobe a TUI e a supervisiona.</summary>
    Supervise,

    /// <summary>Executa migrações SQLite e encerra.</summary>
    Migrate
}

public sealed record CliArguments(CliMode Mode, string[] HostArgs);

public static class CliArgumentsParser
{
    // Aceita --migrate; o resto vai para o host.
    public static CliArguments Parse(string[] args)
    {
        var mode = CliMode.Supervise;
        var hostArgs = new List<string>();

        for (var index = 0; index < args.Length; index++)
        {
            var argument = args[index];

            if (argument.Equals("--migrate", StringComparison.OrdinalIgnoreCase))
            {
                mode = CliMode.Migrate;
                continue;
            }

            hostArgs.Add(argument);
        }

        return new CliArguments(mode, hostArgs.ToArray());
    }
}