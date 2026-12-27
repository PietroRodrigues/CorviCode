// Parsing puro dos argumentos da CLI: sem I/O, sem estado global, testável.
// Origem: superfície de comandos do programa corvi.
// Finalidade: transformar args em um CliOptions determinístico; ambiguidades
// viram UsageError em vez de exceção.
using Cst = Contracts.Constants.Constants;

namespace CorviCode.Cli;

public enum CliMode
{
    /// <summary>Abre o REPL interativo.</summary>
    Repl,

    /// <summary>Imprime a ajuda e encerra.</summary>
    Help,

    /// <summary>Imprime a configuração resolvida e encerra.</summary>
    Settings,

    /// <summary>Lista os modelos do servidor e encerra.</summary>
    ListModels,

    /// <summary>Executa as migrações SQLite e encerra.</summary>
    Migrate,

    /// <summary>Argumentos inválidos: imprime o erro de uso e encerra.</summary>
    Error
}

/// <summary>
/// Resultado do parsing. Quando <see cref="UsageError"/> não é nulo, o modo é
/// <see cref="CliMode.Error"/> e a mensagem explica o problema.
/// </summary>
public sealed record CliOptions(CliMode Mode, string? Model, string? UsageError)
{
    public static CliOptions Parse(string[] args)
    {
        CliMode? mode = null;
        string? model = null;
        string? error = null;

        void SetMode(CliMode candidate)
        {
            if (mode is not null && mode != candidate)
            {
                error = Cst.Cli.ConflictingActions;
                return;
            }

            mode = candidate;
        }

        for (var index = 0; index < args.Length; index++)
        {
            var arg = args[index];

            switch (arg)
            {
                case Cst.Cli.HelpFlag:
                case Cst.Cli.HelpFlagLong:
                case Cst.Cli.HelpFlagShort:
                    SetMode(CliMode.Help);
                    break;

                case Cst.Cli.SettingsFlag:
                case Cst.Cli.SettingsFlagLong:
                    SetMode(CliMode.Settings);
                    break;

                case Cst.Cli.MigrateFlag:
                    SetMode(CliMode.Migrate);
                    break;

                case Cst.Cli.ModelFlag:
                case Cst.Cli.ModelFlagLong:
                    if (index + 1 >= args.Length)
                    {
                        error = Cst.Cli.MissingModelValue;
                        mode = CliMode.Error;
                    }
                    else if (string.Equals(args[index + 1], Cst.Cli.ModelListKeyword, StringComparison.OrdinalIgnoreCase))
                    {
                        SetMode(CliMode.ListModels);
                        index++;
                    }
                    else
                    {
                        model = args[index + 1];
                        SetMode(CliMode.Repl);
                        index++;
                    }

                    break;

                default:
                    if (arg.StartsWith('-') && arg.Length > 1)
                    {
                        error = string.Format(
                            Cst.Cli.UnknownArgumentTemplate,
                            arg,
                            Cst.Cli.UsageHint);
                        mode = CliMode.Error;
                    }
                    else
                    {
                        // Argumento posicional solto: a v1 não aceita prompts inline.
                        error = string.Format(
                            Cst.Cli.UnknownArgumentTemplate,
                            arg,
                            Cst.Cli.UsageHint);
                        mode = CliMode.Error;
                    }

                    break;
            }

            if (mode == CliMode.Error)
            {
                break;
            }
        }

        if (mode == CliMode.Error)
        {
            return new CliOptions(CliMode.Error, model, error ?? Cst.Cli.UsageHint);
        }

        return new CliOptions(mode ?? CliMode.Repl, model, null);
    }
}