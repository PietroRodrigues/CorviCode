// Inicia a TUI .NET (Terminal.Gui) como único processo de interface.
// A TUI compõe o próprio host (Core + Ollama + ferramentas) no mesmo processo:
// não há Bun, não há serviço local separado e não há NDJSON entre UI e núcleo.
// O Job Object mantém a árvore junto: Shift+F5/Ctrl+C do depurador derruba tudo.
using System.ComponentModel;
using Contracts.Constants;
using Infrastructure.Diagnostics;

namespace Harness.Process;

public static class RepoRoot
{
    public static string Find()
    {
        foreach (var start in new[] { AppContext.BaseDirectory, Directory.GetCurrentDirectory() })
        {
            var directory = new DirectoryInfo(start);

            while (directory is not null)
            {
                var marker = Path.Combine(
                    directory.FullName,
                    Constants.Paths.SourceFolderName,
                    Constants.Paths.TuiFolderName,
                    Constants.Paths.TuiProjectFileName);
                if (File.Exists(Path.Combine(directory.FullName, Constants.Paths.GlobalJsonFileName)) &&
                    File.Exists(marker))
                {
                    return directory.FullName;
                }

                directory = directory.Parent;
            }
        }

        throw new DirectoryNotFoundException(string.Format(
            Constants.Messages.RepoRootNotFoundTemplate,
            Constants.Paths.GlobalJsonFileName,
            Constants.Paths.TuiRelativeDisplay));
    }
}

public sealed class TuiProcessSupervisor
{
    private readonly string _root;
    private readonly string _supervisorLog;
    private readonly IReadOnlyDictionary<string, string> _environment;

    /// <summary>PID do processo da TUI iniciado, ou 0 se ainda não foi iniciado.</summary>
    public int TuiProcessId { get; private set; }

    public TuiProcessSupervisor(
        string? root = null,
        IReadOnlyDictionary<string, string>? environment = null)
    {
        _root = root ?? RepoRoot.Find();
        _supervisorLog = Path.Combine(
            _root,
            Constants.Paths.ArtifactsFolderName,
            Constants.Paths.DebugFolderName,
            Constants.Paths.SupervisorLogFileName);
        _environment = environment ?? new Dictionary<string, string>();
    }

    public async Task<int> RunAsync(CancellationToken cancellationToken = default)
    {
        if (!Directory.Exists(Workspace))
        {
            await Console.Error.WriteLineAsync(string.Format(
                Constants.Messages.WorkspaceNotFoundTemplate,
                Constants.Protocol.HostLogPrefix,
                Workspace));
            return 1;
        }

        if (Environment.GetEnvironmentVariable(Constants.Env.PiSkipTui) == Constants.Protocol.TrueValue)
        {
            await Console.Error.WriteLineAsync(string.Format(
                Constants.Messages.TuiSkippedTemplate,
                Constants.Protocol.HostLogPrefix,
                Constants.Env.PiSkipTui,
                Constants.Protocol.TrueValue));
            return 0;
        }

        var target = ResolveTuiTarget();
        if (target is null)
        {
            var message = string.Format(
                Constants.Messages.TuiAssemblyMissingTemplate,
                Constants.Protocol.HostLogPrefix,
                Constants.Paths.TuiRelativeDisplay);
            Log(message);
            await Console.Error.WriteLineAsync(message);
            return 1;
        }

        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

        // Nova execução começa com o log limpo do supervisor.
        DiagnosticsPaths.Reset(_supervisorLog);

        ConsoleCancelEventHandler onCancel = (_, args) =>
        {
            args.Cancel = true;
            stop.Cancel();
        };

        Console.CancelKeyPress += onCancel;

        Log(string.Format(
            Constants.Messages.SupervisorRootResolved,
            _root,
            Workspace,
            target.Value.Assembly,
            Constants.Paths.TuiRelativeDisplay));

        // O Job Object mantém a TUI junto: quando este processo morre
        // (inclusive por Shift+F5 no VS Code) o kernel encerra a árvore.
        using var job = ProcessJob.CreateForCurrentProcess();
        Log(string.Format(Constants.Messages.SupervisorJobCreated, job is not null));

        System.Diagnostics.Process? tui = null;

        try
        {
            tui = StartTui(target.Value);
            TuiProcessId = tui.Id;

            if (job is not null)
            {
                job.Assign(tui);
            }

            await Console.Error.WriteLineAsync(string.Format(
                Constants.Messages.TuiStartedTemplate,
                Constants.Protocol.HostLogPrefix,
                tui.Id));
            Log(string.Format(Constants.Messages.SupervisorTuiStarted, tui.Id));

            await tui.WaitForExitAsync(stop.Token);

            Log(string.Format(
                Constants.Messages.SupervisorProcessExited,
                Constants.ProcessNames.Tui,
                tui.ExitCode));
        }
        catch (OperationCanceledException)
        {
            await Console.Error.WriteLineAsync(string.Format(
                Constants.Messages.TuiStoppingTemplate,
                Constants.Protocol.HostLogPrefix));
            KillTree(tui);
        }
        catch (Exception ex) when (ex is Win32Exception or FileNotFoundException or DirectoryNotFoundException)
        {
            Log(string.Format(Constants.Messages.SupervisorError, ex.Message));
            await Console.Error.WriteLineAsync(string.Format(
                Constants.Messages.TuiRuntimeUnavailableTemplate,
                Constants.Protocol.HostLogPrefix,
                ex.Message));
            return 1;
        }
        finally
        {
            Log(Constants.Messages.SupervisorStopping);

            if (tui is not null)
            {
                KillTree(tui);
            }

            Console.CancelKeyPress -= onCancel;
        }

        // Ctrl+C é uma saída normal: nunca devolve código 1 ao depurador.
        return 0;
    }

    private string Workspace
    {
        get
        {
            var configured = _environment.TryGetValue(Constants.Env.PiWorkspace, out var value)
                ? value
                : Environment.GetEnvironmentVariable(Constants.Env.PiWorkspace);

            return Path.GetFullPath(string.IsNullOrWhiteSpace(configured) ? _root : configured);
        }
    }

    /// <summary>
    /// Localiza o executável da TUI: instalação empacotada (exe/dll ao lado do
    /// harness) ou build de desenvolvimento em artifacts/bin.
    /// </summary>
    private TuiTarget? ResolveTuiTarget()
    {
        var baseDirectory = AppContext.BaseDirectory;

        // Instalação empacotada: exe ao lado do launcher ou na pasta "tui".
        var packaged = Path.Combine(baseDirectory, Constants.Paths.TuiWindowsAssemblyFileName);
        if (File.Exists(packaged))
        {
            return new TuiTarget(packaged, [], baseDirectory);
        }

        var packagedDll = Path.Combine(baseDirectory, Constants.Paths.TuiAssemblyFileName);
        if (File.Exists(packagedDll))
        {
            return new TuiTarget(
                Constants.ProcessNames.Dotnet,
                [packagedDll],
                baseDirectory);
        }

        var installed = Path.Combine(
            Path.GetDirectoryName(Path.GetFullPath(baseDirectory))!,
            Constants.Paths.TuiInstallFolderName,
            Constants.Paths.TuiWindowsAssemblyFileName);
        if (File.Exists(installed))
        {
            return new TuiTarget(
                installed,
                [],
                Path.GetDirectoryName(installed)!);
        }

        foreach (var configuration in Constants.Paths.TuiConfigurations)
        {
            var candidate = Path.Combine(
                _root,
                Constants.Paths.ArtifactsFolderName,
                Constants.Paths.BinFolderName,
                Constants.Paths.TuiFolderName,
                configuration,
                Constants.Paths.TuiAssemblyFileName);

            if (File.Exists(candidate))
            {
                return new TuiTarget(
                    Constants.ProcessNames.Dotnet,
                    [candidate],
                    Path.GetDirectoryName(candidate)!);
            }
        }

        return null;
    }

    private System.Diagnostics.Process StartTui(TuiTarget target)
    {
        var startInfo = new System.Diagnostics.ProcessStartInfo(target.Assembly)
        {
            WorkingDirectory = Workspace,
            UseShellExecute = false
        };

        foreach (var argument in target.Arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        foreach (var pair in _environment)
        {
            startInfo.Environment[pair.Key] = pair.Value;
        }

        // A TUI resolve o workspace e escreve os logs a partir daqui.
        startInfo.Environment[Constants.Env.PiWorkspace] = Workspace;

        // Diagnóstico ligado por padrão quando a TUI nasce do supervisor.
        if (!startInfo.Environment.ContainsKey(Constants.Env.PiDebug))
        {
            startInfo.Environment[Constants.Env.PiDebug] = Constants.Protocol.TrueValue;
        }

        Log(string.Format(
            Constants.Messages.SupervisorTuiStarting,
            startInfo.FileName,
            string.Join(Constants.Protocol.Space, startInfo.ArgumentList),
            startInfo.WorkingDirectory));

        var tui = System.Diagnostics.Process.Start(startInfo)
            ?? throw new InvalidOperationException(string.Format(
                Constants.Messages.CannotStartExecutableTemplate,
                target.Assembly));

#if WINDOWS
        // Sem o Job Object, um Shift+F5 deixaria a TUI órfã no terminal.
        WindowsJob.Assign(tui.Handle);
#endif

        return tui;
    }

    private readonly record struct TuiTarget(string Assembly, IReadOnlyList<string> Arguments, string Directory);

    private void Log(string message)
    {
        DiagnosticsPaths.Append(
            _supervisorLog,
            string.Format(Constants.Messages.LogStartupStep, Constants.Messages.SupervisorStep, message));
    }

    private static void KillTree(System.Diagnostics.Process? process)
    {
        if (process is null || process.HasExited)
        {
            return;
        }

        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch (InvalidOperationException)
        {
            // O processo saiu entre a verificação e o Kill.
        }
    }
}