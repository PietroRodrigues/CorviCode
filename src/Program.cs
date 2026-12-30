// Composition Root do CorviCode: ponto único de entrada.
// Despacha os argumentos para os módulos: Tui (padrão, decisão D1 do
// docs/BacklogTUI.md), Cli/REPL (--mini) e modos one-shot
// (-m list, -s, --migrate, -h).
// Fluxo de entrega: CI em main e Release publicada por tag v* (release.yml).
using CorviCode.Cli;
using CorviCode.Tui.App;
using Contracts.Constants;
using CorviCode.Configuration;

EnvFileLoader.Load();

var options = CliOptions.Parse(args);

// Regra D1 sem TTY: com stdin/stdout redirecionado (pipe/CI) a TUI não pode
// abrir — cai para o REPL mini com aviso, nunca trava sem terminal.
if (options.Mode == CliMode.Tui &&
    (Console.IsInputRedirected || Console.IsOutputRedirected))
{
    Console.Error.WriteLine(Constants.Cli.MiniFallbackNotice);
    options = options with { Mode = CliMode.Repl };
}

return options.Mode == CliMode.Tui
    ? TuiApplication.Run()
    : CliApplication.Run(options);