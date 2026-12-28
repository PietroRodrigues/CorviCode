// Loop interativo (REPL) da CLI: lê linhas do stdin, executa slash commands
// e turnos do agente, com cancelamento por Ctrl+C.
// Origem: superfície de REPL do programa corvi.
// Finalidade: orquestrar a conversa no terminal; o estado vive no Core
// (SessionOrchestratorRegistry) e a renderização no CliEventSink.
using CorviCode.App;
using Contracts.Protocol;
using Cst = Contracts.Constants.Constants;

namespace CorviCode.Cli;

public sealed class CliRepl(
    TurnService turns,
    CliEventSink sink,
    TextReader input,
    TextWriter output)
{
    private readonly string _sessionId = Guid.NewGuid().ToString(Cst.Formats.GuidN);
    private CancellationTokenSource? _turn;
    private IReadOnlyList<ModelListEntry> _lastModels = [];
    private bool _exit;

    public async Task RunAsync(
        string initialModel,
        string workspace,
        CancellationToken cancellationToken)
    {
        var model = turns.DefaultModel;
        if (!string.IsNullOrWhiteSpace(initialModel))
        {
            model = await TrySwitchModelAsync(initialModel, cancellationToken);
        }

        WriteLine(CliFormatter.Banner(model, workspace));
        WriteLine(CliFormatter.SlashHelp());

        ConsoleCancelEventHandler onCancel = (_, args) =>
        {
            args.Cancel = true;
            if (_turn is { } cts && !cts.IsCancellationRequested)
            {
                cts.Cancel();
            }
            else
            {
                _exit = true;
            }
        };

        Console.CancelKeyPress += onCancel;
        try
        {
            while (!_exit && !cancellationToken.IsCancellationRequested)
            {
                Write(Cst.Cli.ReplPrompt);
                var line = input.ReadLine();
                if (line is null)
                {
                    break; // stdin encerrado (EOF): sai graceful
                }

                line = line.Trim();
                if (line.Length == 0)
                {
                    continue;
                }

                if (line.StartsWith('/'))
                {
                    await HandleCommandAsync(line, cancellationToken);
                    continue;
                }

                await RunTurnAsync(line, cancellationToken);
            }
        }
        finally
        {
            Console.CancelKeyPress -= onCancel;
            _turn?.Dispose();
        }

        WriteLine(CliFormatter.Farewell());
    }

    private async Task RunTurnAsync(string text, CancellationToken cancellationToken)
    {
        using var cts = new CancellationTokenSource();
        _turn = cts;
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(
            cts.Token,
            cancellationToken);

        var correlationId = Guid.NewGuid().ToString(Cst.Formats.GuidN);
        sink.BeginTurn(turns.ActiveModel(_sessionId));
        try
        {
            await turns.RunTurnAsync(_sessionId, text, correlationId, linked.Token);
        }
        catch (OperationCanceledException)
        {
            WriteLine(string.Empty);
            WriteLine(CliFormatter.TurnCancelled());
            // Garante que o turno pendente feche no Core mesmo após o cancel.
            try
            {
                await turns.CancelAsync(_sessionId, CancellationToken.None);
            }
            catch
            {
                // Melhor esforço: o cancelamento já foi pedido.
            }
        }
        catch (Exception ex)
        {
            WriteLine(string.Empty);
            WriteLine(CliFormatter.GenericFailure(ex.Message));
        }
        finally
        {
            sink.EndTurn();
            _turn = null;
        }
    }

    private async Task HandleCommandAsync(string line, CancellationToken cancellationToken)
    {
        var (command, argument) = SplitCommand(line);

        switch (command)
        {
            case Cst.Cli.SlashSair:
            case Cst.Cli.SlashExit:
                _exit = true;
                break;

            case Cst.Cli.SlashHelp:
                WriteLine(CliFormatter.SlashHelp());
                break;

            case Cst.Cli.SlashClear:
                await ClearContextAsync(cancellationToken);
                break;

            case Cst.Cli.SlashModel:
                await HandleModelCommandAsync(argument, cancellationToken);
                break;

            default:
                WriteLine(CliFormatter.UnknownSlashCommand(command));
                break;
        }
    }

    private async Task ClearContextAsync(CancellationToken cancellationToken)
    {
        var correlationId = Guid.NewGuid().ToString(Cst.Formats.GuidN);
        try
        {
            await turns.ClearAsync(_sessionId, correlationId, cancellationToken);
            WriteLine(CliFormatter.ContextCleared());
        }
        catch (Exception ex)
        {
            WriteLine(CliFormatter.GenericFailure(ex.Message));
        }
    }

    private async Task HandleModelCommandAsync(string argument, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(argument))
        {
            await ListModelsAsync(cancellationToken);
            return;
        }

        // Número (1-based) na última lista; senão, nome.
        if (int.TryParse(argument, out var position))
        {
            if (_lastModels.Count == 0)
            {
                WriteLine(CliFormatter.RunModelFirst());
                return;
            }

            if (position < 1 || position > _lastModels.Count)
            {
                WriteLine(CliFormatter.ModelIndexOutOfRange(_lastModels.Count));
                return;
            }

            await TrySwitchModelAsync(_lastModels[position - 1].Name, cancellationToken);
            return;
        }

        await TrySwitchModelAsync(argument, cancellationToken);
    }

    private async Task ListModelsAsync(CancellationToken cancellationToken)
    {
        try
        {
            var result = await turns.ListModelsAsync(_sessionId, cancellationToken);
            if (!result.Ok)
            {
                WriteLine(CliFormatter.ModelListError(
                    result.Error ?? CliFormatter.ServerUnavailable()));
                return;
            }

            _lastModels = result.Models;
            WriteLine(CliFormatter.ModelList(result.Models));
        }
        catch (Exception ex)
        {
            WriteLine(CliFormatter.GenericFailure(ex.Message));
        }
    }

    private async Task<string> TrySwitchModelAsync(string model, CancellationToken cancellationToken)
    {
        var correlationId = Guid.NewGuid().ToString(Cst.Formats.GuidN);
        try
        {
            // Valida contra a lista dinâmica antes de trocar (paridade TUI).
            var listing = await turns.ListModelsAsync(_sessionId, cancellationToken);
            if (listing.Ok)
            {
                _lastModels = listing.Models;
                var known = listing.Models.Any(entry =>
                    string.Equals(entry.Name, model, StringComparison.OrdinalIgnoreCase));
                if (!known)
                {
                    WriteLine(CliFormatter.ModelNotFound(model));
                    return turns.DefaultModel;
                }
            }
            // Servidor indisponível: segue com o nome pedido (o Core decide).

            await turns.SwitchModelAsync(_sessionId, model, correlationId, cancellationToken);
            WriteLine(CliFormatter.ModelSwitched(model));
            return model;
        }
        catch (Exception ex)
        {
            WriteLine(CliFormatter.GenericFailure(ex.Message));
            return turns.DefaultModel;
        }
    }

    private static (string Command, string Argument) SplitCommand(string line)
    {
        var space = line.IndexOf(' ');
        if (space < 0)
        {
            return (line, string.Empty);
        }

        return (line[..space], line[(space + 1)..].Trim());
    }

    private void Write(string text)
    {
        output.Write(text);
        output.Flush();
    }

    private void WriteLine(string text)
    {
        output.WriteLine(text);
        output.Flush();
    }
}