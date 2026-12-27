// Esqueleto mínimo da TUI (tarefa RNF-02): janela + rótulo de boas-vindas + saída.
// Origem: módulo TUI como src/Tui/ no mesmo assembly corvi (docs/BacklogTUI.md, D1/D2)
// e padrão de ciclo de vida da implementação de referência (git show a6574da:
// src/Tui.TerminalGui/App/TerminalGuiApplication.cs — Application.Create + Init +
// RunAsync(root, ct, onError)).
// Finalidade: comprovar o dispatch padrão do Program.cs e o ciclo de vida do
// Terminal.Gui v2; views, estado e serviços chegam nas tarefas RF/RNF seguintes.
// Observação: nenhum literal de UI aqui — textos vêm de Constants (guardrail).
using Terminal.Gui.App;
using Terminal.Gui.Input;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;
using Cst = Contracts.Constants.Constants;

namespace CorviCode.Tui;

public static class TuiApplication
{
    public static int Run(CancellationToken cancellationToken = default)
    {
        IApplication? app = Application.Create();
        if (app is null)
        {
            return ExitCodes.Failure;
        }

        // Init materializa o driver: sem ele, RunAsync lança NotInitializedException.
        app.Init();

        var root = new SkeletonWindow(app)
        {
            Title = Cst.Cli.AppName,
            Width = Dim.Fill(),
            Height = Dim.Fill()
        };

        var label = new Label
        {
            Text = string.Format(Cst.TuiSkeleton.Welcome, Cst.Cli.AppName),
            X = Pos.Center(),
            Y = Pos.Center()
        };
        root.Add(label);

        // Rede de segurança: em terminais cooked o Ctrl+C chega como sinal;
        // cancela o encerramento bruto (a tecla em raw mode é tratada na janela).
        ConsoleCancelEventHandler onCancel = (_, args) => args.Cancel = true;
        Console.CancelKeyPress += onCancel;

        try
        {
            // SetFocus() antes do RunAsync não sobrevive à montagem da
            // hierarquia: garante o foco na janela quando a sessão inicia.
            app.SessionBegun += (_, _) => root.SetFocus();
            app.RunAsync(root, cancellationToken, OnError).GetAwaiter().GetResult();
        }
        finally
        {
            Console.CancelKeyPress -= onCancel;
            app.Dispose();
        }

        return ExitCodes.Success;
    }

    private static bool OnError(Exception exception)
    {
        Console.Error.WriteLine(exception);
        return true;
    }

    private static class ExitCodes
    {
        public const int Success = 0;
        public const int Failure = 1;
    }

    /// <summary>Janela do esqueleto: Esc encerra graciosamente (RequestStop).</summary>
    private sealed class SkeletonWindow(IApplication app) : Window
    {
        protected override bool OnKeyDown(Key key)
        {
            if (key == Key.Esc)
            {
                app.RequestStop();
                return true;
            }

            return base.OnKeyDown(key);
        }
    }
}