// Notificação temporária não modal no canto superior direito
// (FIX_TUI_MENU §8).
// Finalidade: popup discreto (indicador + título + mensagem + borda sutil)
// que flutua sobre a interface — não ocupa espaço do layout vertical, não
// recebe foco, não bloqueia o teclado e não modifica a posição do chat.
// A expiração é administrada pelo TuiApplication (timer único reiniciável,
// referência ShowNotice); a view recebe somente informação de apresentação.
using Terminal.Gui.Drawing;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;
using Cst = Contracts.Constants.Constants;

namespace CorviCode.Tui.Views;

public sealed class ToastView : View
{
    /// <summary>Borda (2 colunas) + espaçamento interno (1 de cada lado).</summary>
    public const int HorizontalChrome = 4;

    /// <summary>Linhas de borda (topo e base).</summary>
    private const int VerticalChrome = 2;

    public ToastView()
    {
        Theme.Apply(this);
        Visible = false;
        CanFocus = false;
        BorderStyle = LineStyle.Single;
    }

    /// <summary>
    /// Constrói o conteúdo (indicador + título e mensagem quebrada em linhas
    /// dentro de <paramref name="maxTextWidth"/>) e devolve o tamanho total
    /// necessário (bordas inclusas). O posicionamento no canto superior
    /// direito é responsabilidade de <c>TerminalGuiLayout.ShowToast</c>.
    /// </summary>
    public (int Width, int Height) Render(string title, string message, int maxTextWidth)
    {
        RemoveAll();

        var budget = Math.Max(8, maxTextWidth);
        var lines = WrapText(message, budget);
        var titleLine = Truncate($"{Cst.TuiGlyphs.Gear} {title}", budget);

        var contentWidth = Math.Min(
            budget,
            Math.Max(
                titleLine.Length,
                lines.Count == 0 ? 0 : lines.Max(line => line.Length)));

        AddText(titleLine, row: 0, accent: true);
        for (var index = 0; index < lines.Count; index++)
        {
            AddText(lines[index], row: index + 1, accent: false);
        }

        return (contentWidth + HorizontalChrome, lines.Count + 1 + VerticalChrome);
    }

    private void AddText(string text, int row, bool accent)
    {
        var label = new Label
        {
            Text = text,
            X = Pos.Absolute(1),
            Y = Pos.Absolute(row),
            Width = Dim.Fill(1),
            Height = Dim.Absolute(1)
        };

        if (accent)
        {
            Theme.ApplyAccent(label);
        }
        else
        {
            Theme.Apply(label);
        }

        Add(label);
    }

    /// <summary>
    /// Quebra a mensagem por palavras (sem cortar no meio quando houver
    /// espaço disponível) dentro de <paramref name="width"/>; preserva as
    /// quebras de linha explícitas.
    /// </summary>
    private static List<string> WrapText(string text, int width)
    {
        List<string> lines = [];
        foreach (var raw in text.Split('\n'))
        {
            var paragraph = raw.TrimEnd('\r');
            if (paragraph.Length == 0)
            {
                lines.Add(string.Empty);
                continue;
            }

            var start = 0;
            while (start < paragraph.Length)
            {
                var end = Math.Min(start + width, paragraph.Length);
                if (end < paragraph.Length)
                {
                    var space = paragraph.LastIndexOf(' ', end - start - 1, end - start);
                    if (space > start)
                    {
                        end = space;
                    }
                }

                lines.Add(paragraph[start..end].TrimEnd());
                start = end;
                while (start < paragraph.Length && paragraph[start] == ' ')
                {
                    start++;
                }
            }
        }

        return lines;
    }

    private static string Truncate(string text, int width) =>
        text.Length <= width ? text : text[..width];
}