// Testes para o Job Object (Windows).
using System.Diagnostics;
using Harness.Process;
using Xunit;

namespace Host.Tests;

public class ProcessJobTests
{
    [Fact]
    public void CreateForCurrentProcess_NoThrow()
    {
        // Fora do Windows retorna null; no Windows retorna o job.
        var job = ProcessJob.CreateForCurrentProcess();

        if (OperatingSystem.IsWindows())
        {
            Assert.NotNull(job);
            job.Dispose();
        }
        else
        {
            Assert.Null(job);
        }
    }

    [Fact]
    public void Assign_NonExistentProcess_False()
    {
        var job = ProcessJob.CreateForCurrentProcess();
        if (job is null)
        {
            // No Windows sempre cria; fora dele é no-op.
            Assert.Null(job);
            return;
        }

        using var proc = Process.Start(new ProcessStartInfo("cmd", "/c exit 0")
        {
            UseShellExecute = false,
            CreateNoWindow = true
        })!;
        proc.WaitForExit();

        var result = job.Assign(proc);
        Assert.False(result);

        job.Dispose();
    }

    [Fact]
    public void Dispose_AfterDispose_NoThrow()
    {
        var job = ProcessJob.CreateForCurrentProcess();
        if (job is not null)
        {
            job.Dispose();
            job.Dispose(); // Segunda vez não deve lançar.
        }
    }
}




