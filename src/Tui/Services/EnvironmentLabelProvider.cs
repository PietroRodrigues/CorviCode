// Rótulo de ambiente do StatusBar (RF-09/BT-07): "cwd · git: <branch> · ADM|Usuário padrão".
// Origem: port de ui/environment.ts da TUI OpenTUI (best-effort: nunca lança,
// dependências injetáveis para teste — o mesmo padrão de DI do TS legado).
// Finalidade: compor o rótulo da linha 1 do rodapé sem I/O acoplado à view.
using System.Diagnostics;
using Contracts.Constants;
using CorviCode.SystemProcess;
using Cst = Contracts.Constants.Constants;

namespace CorviCode.Tui.Services;

public sealed class EnvironmentLabelProvider
{
    private static readonly TimeSpan ElevationTimeout = TimeSpan.FromMilliseconds(800);

    /// <summary>Diretório atual (injetável em testes).</summary>
    public Func<string, string> CwdProvider { get; set; } = _ => Directory.GetCurrentDirectory();

    /// <summary>Branch do git do workspace (GitBranchReader; "—" se indisponível).</summary>
    public Func<string, string> BranchProvider { get; set; } = workspace => GitBranchReader.Read(workspace);

    /// <summary>Detecção de elevação (null = não identificado; nunca lança).</summary>
    public Func<string, bool?> ElevationProvider { get; set; } = _ => DetectElevation();

    /// <summary>
    /// Compõe o rótulo; qualquer falha vira string vazia (o StatusBar então
    /// cai no comportamento sem rótulo — a UI nunca derruba por diagnóstico).
    /// </summary>
    public string Build(string workspace)
    {
        try
        {
            var cwd = SafeCall(CwdProvider, workspace);
            if (string.IsNullOrWhiteSpace(cwd))
            {
                cwd = workspace;
            }

            var branch = SafeCall(BranchProvider, workspace);
            var who = SafeCallNullable(ElevationProvider, workspace) == true
                ? Cst.TuiText.AdminLabel
                : Cst.TuiText.UserLabel;

            var branchPart = string.IsNullOrWhiteSpace(branch) ||
                               branch == Cst.Protocol.UnknownBranch
                ? string.Empty
                : $" · {Cst.TuiText.GitBranchLabel}{branch}";

            return $"{cwd}{branchPart} · {who}";
        }
        catch
        {
            return string.Empty;
        }
    }

    private static string SafeCall(Func<string, string> provider, string arg)
    {
        try
        {
            return provider(arg) ?? string.Empty;
        }
        catch
        {
            return string.Empty;
        }
    }

    private static bool? SafeCallNullable(Func<string, bool?> provider, string arg)
    {
        try
        {
            return provider(arg);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Windows: "net session" só responde para administradores (timeout 800 ms,
    /// best-effort). Demais plataformas: não identificado (null).
    /// </summary>
    private static bool? DetectElevation()
    {
        if (!OperatingSystem.IsWindows())
        {
            return null;
        }

        try
        {
            var startInfo = new ProcessStartInfo("net", "session")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };

            using var process = Process.Start(startInfo);
            if (process is null)
            {
                return null;
            }

            if (!process.WaitForExit(ElevationTimeout))
            {
                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch
                {
                    // Melhor esforço: o timeout já protege a UI.
                }

                return null;
            }

            return process.ExitCode == 0;
        }
        catch
        {
            return null;
        }
    }
}