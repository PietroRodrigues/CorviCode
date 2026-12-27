// Composition Root do CorviCode: ponto único de entrada.
// Despacha os argumentos para o módulo Cli (REPL interativo e modos one-shot).
// A TUI futura (src/Tui.TerminalGui) será mais um módulo despachado aqui.
using CorviCode.Cli;
using Harness.Configuration;

EnvFileLoader.Load();

var options = CliOptions.Parse(args);
return CliApplication.Run(options);