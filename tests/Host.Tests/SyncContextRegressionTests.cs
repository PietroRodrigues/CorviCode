// Regressão da causa raiz do turno congelado em "pensando…" (FIX_TUI Fase 1).
//
// Diagnóstico (dump do processo travado + gcroot): fluxos assíncronos iniciados
// na thread de UI capturam o SynchronizationContext do Terminal.Gui
// (MainLoopSyncContext). Após o primeiro await pendente, a continuação é
// postada em ApplicationImpl._postedCallbacks — fila que o loop não drena
// enquanto ocioso — e o fluxo congela para sempre (sem evento, sem erro,
// sem timeout). O TuiApplication agora inicia esses fluxos via Task.Run
// (StartDetached): a thread pool não herda o SynchronizationContext, logo a
// continuação nunca é postada na fila da UI.
//
// Nota de estrutura: o contexto "preso" é instalado apenas ao REDOR da
// chamada que inicia o fluxo e restaurado em seguida. Um await do próprio
// teste sob o contexto preso congelaria o teste — que é exatamente o bug
// comprovado aqui (a suíte original hangou nesse padrão até a reestruturação).
using Contracts.Models;
using Infrastructure.Persistence;
using Xunit;
using Cst = Contracts.Constants.Constants;

namespace Host.Tests;

public class SyncContextRegressionTests : IDisposable
{
    private readonly string _directory = Path.Combine(
        Path.GetTempPath(),
        "corvicode-syncctx-" + Guid.NewGuid().ToString("N"));

    /// <summary>
    /// Simula o loop do Terminal.Gui travado: captura os posts e nunca os
    /// executa (a fila _postedCallbacks não é drenada enquanto ocioso).
    /// </summary>
    private sealed class NeverDrainedSyncContext : SynchronizationContext
    {
        public override void Post(SendOrPostCallback d, object? state)
        {
            // Capturado e descartado: é exatamente este o congelamento.
        }

        public override void Send(SendOrPostCallback d, object? state) => d(state);
    }

    [Fact]
    public async Task Continuacao_ComContextoUiCapturadoEPreso_NaoRetorna_MasViaThreadPool_Retorna()
    {
        // Padrão antigo (fluxo direto na "thread de UI"): a continuação do
        // await é registrada sob o contexto preso e postada numa fila que
        // nunca drena — o retorno jamais acontece.
        var primeiro = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var primeiraRetornou = false;
        SynchronizationContext.SetSynchronizationContext(new NeverDrainedSyncContext());
        try
        {
            _ = ContinuarDepoisDeAsync(primeiro.Task, () => primeiraRetornou = true);
            primeiro.SetResult();
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(null);
        }

        await Task.Delay(200);
        Assert.False(primeiraRetornou);

        // Padrão novo (StartDetached → Task.Run): mesmo iniciado a partir de
        // uma thread com o contexto preso, a thread pool não o herda e a
        // continuação executa.
        var segundo = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var segundaRetornou = false;
        SynchronizationContext.SetSynchronizationContext(new NeverDrainedSyncContext());
        try
        {
            _ = Task.Run(async () =>
            {
                await segundo.Task;
                segundaRetornou = true;
            });
            segundo.SetResult();
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(null);
        }

        await WaitForAsync(() => segundaRetornou);
        Assert.True(segundaRetornou);
    }

    [Fact]
    public async Task ReadAllAsync_ViaThreadPool_ComContextoUiPreso_Conclui()
    {
        Directory.CreateDirectory(_directory);
        var path = Path.Combine(_directory, "transcript.jsonl");
        const int linhas = 500;
        await File.WriteAllTextAsync(
            path,
            string.Concat(Enumerable.Range(0, linhas).Select(
                i => $"{{\"role\":\"user\",\"text\":\"linha {i}\"}}\n")));

        // Leitura real (I/O assíncrono de arquivo) iniciada a partir de uma
        // "thread de UI" com o contexto preso, no padrão do StartDetached.
        Task<IReadOnlyList<LegacySessionMessage>> leitura;
        SynchronizationContext.SetSynchronizationContext(new NeverDrainedSyncContext());
        try
        {
            leitura = Task.Run(() => TranscriptStore.ReadAllAsync(path, CancellationToken.None));
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(null);
        }

        var mensagens = await leitura;

        Assert.Equal(linhas, mensagens.Count);
        Assert.All(mensagens, m => Assert.Equal(Cst.Roles.User, m.Role));
    }

    private static async Task ContinuarDepoisDeAsync(Task antecedent, Action aoRetornar)
    {
        await antecedent;
        aoRetornar();
    }

    private static async Task WaitForAsync(Func<bool> condicao, int timeoutMs = 2000)
    {
        var deadline = Environment.TickCount64 + timeoutMs;
        while (!condicao() && Environment.TickCount64 < deadline)
        {
            await Task.Delay(10);
        }
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_directory, recursive: true);
        }
        catch
        {
            // Limpeza best-effort.
        }

        GC.SuppressFinalize(this);
    }
}