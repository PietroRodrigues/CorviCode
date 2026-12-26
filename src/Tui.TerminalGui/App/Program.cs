// Ponto de entrada da TUI em Terminal.Gui v2.
// Origem: migração da TUI OpenTUI (src/Tui) para .NET puro, sem segundo processo.
// Finalidade: compor o aplicativo e iniciar o loop de renderização da v2.
using CorviCode.Tui.App;
using CorviCode.Tui.Services;

using var cancellation = new CancellationTokenSource();

Console.CancelKeyPress += (_, eventArgs) =>
{
    // Ctrl+C cancela o turno em andamento em vez de derrubar o processo.
    eventArgs.Cancel = true;
    cancellation.Cancel();
};

// TODO(passos seguintes): compor ILlmProvider/AgentOrchestrator vindos do host
// e trocar esta ponte de substituição pela implementação real.
ITurnBridge bridge = new DisconnectedTurnBridge();

var application = new TerminalGuiApplication(bridge);
await application.RunAsync(cancellation.Token);
return 0;