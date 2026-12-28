// Testes da cauda do log do host (RF-14/BT-15): o doctor lê o fim do arquivo
// sem carregá-lo inteiro e descarta linha truncada quando há corte no bloco.
using CorviCode.Tui.Services;
using Xunit;

namespace Host.Tests;

public sealed class HostLogReaderTests : IDisposable
{
    private readonly string _directory = Path.Combine(
        Path.GetTempPath(),
        "corvi-doctor-" + Guid.NewGuid().ToString("N"));

    public HostLogReaderTests() => Directory.CreateDirectory(_directory);

    public void Dispose()
    {
        Directory.Delete(_directory, recursive: true);
    }

    private string WriteFile(string content)
    {
        var path = Path.Combine(_directory, "host.log");
        File.WriteAllText(path, content);
        return path;
    }

    [Fact]
    public void ReadTail_DevolveAsUltimasLinhas()
    {
        var path = WriteFile("linha-1\nlinha-2\nlinha-3\n");

        var tail = HostLogReader.ReadTail(path, maxLines: 2, maxBytes: 65536);

        Assert.Equal(["linha-2", "linha-3"], tail);
    }

    [Fact]
    public void ReadTail_ArquivoAusente_DevolveVazio()
    {
        var path = Path.Combine(_directory, "nao-existe.log");

        var tail = HostLogReader.ReadTail(path, maxLines: 10, maxBytes: 65536);

        Assert.Empty(tail);
    }

    [Fact]
    public void ReadTail_ArquivoVazio_DevolveVazio()
    {
        var path = WriteFile(string.Empty);

        var tail = HostLogReader.ReadTail(path, maxLines: 10, maxBytes: 65536);

        Assert.Empty(tail);
    }

    [Fact]
    public void ReadTail_RespeitaMaxLines()
    {
        var path = WriteFile(string.Join('\n', ["a", "b", "c", "d", "e"]));

        var tail = HostLogReader.ReadTail(path, maxLines: 3, maxBytes: 65536);

        Assert.Equal(["c", "d", "e"], tail);
    }

    [Fact]
    public void ReadTail_BlocoTruncado_DescartaPrimeiraLinhaParcial()
    {
        // Linhas longas o bastante para o corte em maxBytes cair no meio de
        // uma linha: a primeira linha do bloco lido é incompleta e sai.
        var longLine = new string('x', 500);
        var path = WriteFile(string.Join('\n', [longLine, longLine, "ultima-completa"]));

        var tail = HostLogReader.ReadTail(path, maxLines: 10, maxBytes: 700);

        // Bloco lido a partir do byte 317 (meio da 1ª linha): a sobra da
        // 1ª linha é descartada; sobram a 2ª linha completa e a última.
        Assert.Equal([longLine, "ultima-completa"], tail);
    }
}