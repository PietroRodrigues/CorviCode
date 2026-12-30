// Menu/seletor sobreposto: rótulo legível à esquerda e detalhe à direita.
// Origem: CommandMenu.tsx + SelectionPanel.tsx + menuLayout.ts da TUI OpenTUI.
// Finalidade: overlay genérico (menu "/", seletor de sessões/modelos e painéis
// de informação); toda a navegação/ações vivem no App e no estado puro.
using Terminal.Gui.Drawing;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;
using Cst = Contracts.Constants.Constants;

namespace CorviCode.Tui.Views;

public sealed record CommandMenuItem(string Id, string Command, string Label, string Right);

public sealed class CommandMenuView : View
{
    public CommandMenuView()
    {
        Theme.Apply(this);
        Visible = false;
        CanFocus = false;
        BorderStyle = LineStyle.Single;
    }

    /// <summary>
    /// Renderiza cabeçalho, busca, janela deslizante de itens e rodapé.
    /// <paramref name="maxRows"/> é o orçamento de linhas de item calculado
    /// pelo layout (altura dinâmica do menu integrado — FIX_TUI_MENU §4) e é
    /// respeitado EXATAMENTE (FIX_TUI_MENU_CONT P2): <c>null</c> usa o teto
    /// padrão, <c>0</c> não renderiza linhas de itens (nunca "ausência de
    /// limite") e um valor positivo limita as linhas. A janela deslizante
    /// mantém o item selecionado visível em qualquer orçamento.
    /// </summary>
    public void Render(
        string title,
        string pathLabel,
        IReadOnlyList<CommandMenuItem> items,
        int selectedIndex,
        string footer,
        string search = "",
        int? maxRows = null)
    {
        RemoveAll();

        var budget = maxRows is { } requested
            ? Math.Min(requested, Cst.TuiLimits.MenuMaxItemRows)
            : Cst.TuiLimits.MenuMaxItemRows;
        var start = Math.Clamp(selectedIndex - 2, 0, Math.Max(0, items.Count - budget));
        var visible = items.Skip(start).Take(budget).ToList();
        var headerLines = Cst.TuiLimits.MenuHeaderLines;

        AddHeader(title, pathLabel, search);

        var row = headerLines;
        if (items.Count == 0)
        {
            // Sem resultados reais: mensagem apropriada — cedida quando o
            // orçamento é zero, para que o rodapé nunca ultrapasse a altura
            // do menu (FIX_TUI_MENU_CONT P2).
            if (budget > 0)
            {
                AddRow(Cst.TuiText.MenuNoMatches, string.Empty, selected: false, row);
                row++;
            }
        }
        else if (visible.Count == 0)
        {
            // Tela sem espaço para linhas de item: cromo (cabeçalho/rodapé)
            // permanece íntegro, itens são cedidos (nunca o input/status).
            row++;
        }
        else
        {
            for (var index = 0; index < visible.Count; index++)
            {
                var item = visible[index];
                var marker = start + index == selectedIndex
                    ? $" {Cst.TuiText.SelectedMarker} "
                    : "   ";
                AddRow($"{marker}{item.Label}", item.Right, start + index == selectedIndex, row);
                row++;
            }
        }

        AddFooter(row, footer);
    }

    private void AddHeader(string title, string pathLabel, string search)
    {
        var headerText = pathLabel.Length > 0 ? $" {title} · {pathLabel}" : $" {title}";
        var header = new Label
        {
            Text = headerText,
            X = Pos.Absolute(1),
            Y = Pos.Absolute(0),
            Width = Dim.Fill(1),
            Height = Dim.Absolute(1)
        };
        Theme.ApplyAccent(header);
        Add(header);

        var query = search.Length > 0 ? search : Cst.TuiText.SearchPlaceholder;
        var searchLabel = new Label
        {
            Text = $" {Cst.TuiText.SearchLabel}{query}",
            X = Pos.Absolute(1),
            Y = Pos.Absolute(1),
            Width = Dim.Fill(1),
            Height = Dim.Absolute(1)
        };
        Theme.Apply(searchLabel);
        Add(searchLabel);
    }

    private void AddRow(string label, string right, bool selected, int row)
    {
        var left = new Label
        {
            Text = label,
            X = Pos.Absolute(1),
            Y = Pos.Absolute(row),
            Width = Dim.Absolute(Cst.TuiLimits.MenuLabelColumn),
            Height = Dim.Absolute(1)
        };

        var rightLabel = new Label
        {
            Text = right,
            X = Pos.AnchorEnd(right.Length + 2),
            Y = Pos.Absolute(row),
            Width = Dim.Absolute(Math.Max(right.Length, 1)),
            Height = Dim.Absolute(1),
            TextAlignment = Alignment.End
        };

        if (selected)
        {
            Theme.ApplyAccent(left);
            Theme.ApplyAccent(rightLabel);
        }
        else
        {
            Theme.Apply(left);
            Theme.Apply(rightLabel);
        }

        Add(left);
        Add(rightLabel);
    }

    private void AddFooter(int row, string footer)
    {
        var footerLabel = new Label
        {
            Text = $" {footer}",
            X = Pos.Absolute(1),
            Y = Pos.Absolute(row),
            Width = Dim.Fill(1),
            Height = Dim.Absolute(1)
        };
        Theme.Apply(footerLabel);
        Add(footerLabel);
    }
}
