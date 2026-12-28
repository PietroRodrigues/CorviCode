// Cauda do log do host para o doctor (RF-14/BT-15).
// Finalidade: ler as últimas linhas do arquivo de log sem carregar o arquivo
// inteiro (logs podem crescer sem limite entre execuções).
// Guardrail: nenhum literal de UI aqui — o chamador formata via Constants.
using System.Text;

namespace CorviCode.Tui.Services;

internal static class HostLogReader
{
    /// <summary>
    /// Lê até <paramref name="maxLines"/> linhas do fim do arquivo, lendo no
    /// máximo <paramref name="maxBytes"/> do miolo/fim. Arquivo ausente ou
    /// vazio devolve lista vazia. A primeira linha do bloco lido pode estar
    /// truncada (corte no meio de uma linha): é descartada quando houve corte.
    /// </summary>
    internal static IReadOnlyList<string> ReadTail(
        string path,
        int maxLines,
        int maxBytes)
    {
        if (!File.Exists(path))
        {
            return [];
        }

        using var stream = new FileStream(
            path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        var start = Math.Max(0, stream.Length - maxBytes);
        stream.Seek(start, SeekOrigin.Begin);

        using var reader = new StreamReader(stream, Encoding.UTF8);
        var text = reader.ReadToEnd();
        var lines = text.Split(
            '\n',
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        // Bloco truncado no meio: a primeira linha está incompleta.
        if (start > 0 && lines.Length > 0)
        {
            lines = [.. lines[1..]];
        }

        return [.. lines.TakeLast(Math.Max(maxLines, 0))];
    }
}