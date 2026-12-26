// Menu de comandos sobreposto: rótulo legível à esquerda e comando à direita.
// Origem: CommandMenu.tsx + menuLayout.ts da TUI OpenTUI (exibição invertida).
// Finalidade: estrutura base de renderização; navegação/ações completas
// serão ligadas ao CommandMenuStore em passos seguintes.
using CorviCode.Tui.App;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;

namespace CorviCode.Tui.Views;

public sealed record CommandMenuItem(string Id, string Command, string Label, string Right, bool Active = false);

public sealed class CommandMenuView : View
{
    private const int LabelColumn = 58;
    private const int HeaderLines = 2;
    private const int MaxItemRows = 10;

    private IReadOnlyList<CommandMenuItem> _items = [];
    private int _selected;

    public CommandMenuView()
    {
        Theme.Apply(this);
        Visible = false;
    }

    public void Render(IReadOnlyList<CommandMenuItem> items, int selectedIndex, string pathLabel)
    {
        _items = items;
        _selected = selectedIndex;
        RemoveAll();

        // A altura do painel é definida pelo App (overlay sobre o chat);
        // aqui só posicionamos cabeçalho, linhas e rodapé.
        var visible = items.Take(MaxItemRows).ToList();

        AddHeader(pathLabel);

        var row = HeaderLines;
        if (visible.Count == 0)
        {
            AddRow(" Nenhum item corresponde ao filtro.", string.Empty, selected: false, row);
            row++;
        }
        else
        {
            for (var index = 0; index < visible.Count; index++)
            {
                var item = visible[index];
                AddRow($" {item.Label}", item.Right, index == _selected, row);
                row++;
            }
        }

        AddFooter(row);
    }

    private void AddHeader(string pathLabel)
    {
        var title = new Label
        {
            Text = " CorviCode · Menu",
            X = Pos.Absolute(1),
            Y = Pos.Absolute(0),
            Width = Dim.Fill(),
            Height = Dim.Absolute(1)
        };
        Theme.ApplyAccent(title);
        Add(title);

        var path = new Label
        {
            Text = $" {pathLabel}",
            X = Pos.Absolute(1),
            Y = Pos.Absolute(1),
            Width = Dim.Fill(),
            Height = Dim.Absolute(1)
        };
        Theme.Apply(path);
        Add(path);
    }

    private void AddRow(string label, string right, bool selected, int row)
    {
        var left = new Label
        {
            Text = label,
            X = Pos.Absolute(1),
            Y = Pos.Absolute(row),
            Width = Dim.Absolute(LabelColumn),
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

    private void AddFooter(int row)
    {
        var footer = new Label
        {
            Text = " ↑↓ navegar · Enter abrir · Esc fechar",
            X = Pos.Absolute(1),
            Y = Pos.Absolute(row),
            Width = Dim.Fill(),
            Height = Dim.Absolute(1)
        };
        Theme.Apply(footer);
        Add(footer);
    }
}