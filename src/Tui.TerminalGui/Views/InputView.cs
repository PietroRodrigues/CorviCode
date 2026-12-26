// Campo de prompt: TextField da Terminal.Gui v2 com o evento Accepted
// (Enter já vem vinculado ao comando Accept por padrão na v2).
// Origem: InputBar.tsx da TUI OpenTUI.
// Finalidade: capturar o texto do usuário e expor Submitted/ValueChanged;
// o fluxo de um turno vive no App, não aqui.
using CorviCode.Tui.App;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;

namespace CorviCode.Tui.Views;

public sealed class InputView : View
{
    private readonly TextField _field = new()
    {
        X = Pos.Absolute(0),
        Y = Pos.Absolute(0),
        Width = Dim.Fill(),
        Height = Dim.Fill(),
        CanFocus = true
    };

    public event EventHandler<string>? Submitted;

    public event EventHandler<string>? ValueChanged;

    public InputView()
    {
        Theme.Apply(_field);
        _field.Accepted += (_, _) => Submit();
        _field.ValueChanged += (_, _) => ValueChanged?.Invoke(this, Value);
        Add(_field);
    }

    public string Value => _field.Value ?? string.Empty;

    public void Clear() => _field.Value = string.Empty;

    public void FocusField() => _field.SetFocus();

    private void Submit()
    {
        var text = Value.Trim();
        if (text.Length == 0)
        {
            return;
        }

        Submitted?.Invoke(this, text);
    }
}