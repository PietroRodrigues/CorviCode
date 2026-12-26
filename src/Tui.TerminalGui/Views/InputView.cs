// Campo de prompt: TextField da Terminal.Gui v2 com o evento Accepted
// (Enter já vem vinculado ao comando Accept por padrão na v2).
// Origem: InputBar.tsx da TUI OpenTUI + commandInput.ts (o campo é a fonte de
// digitação tanto do prompt quanto do filtro do menu "/").
// Finalidade: capturar o texto do usuário, expor Submitted/ValueChanged e
// permitir que o App intercepte teclas antes do tratamento padrão da v2.
using CorviCode.Tui.App;
using Terminal.Gui.Input;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;
using Cst = Contracts.Constants.Constants;

namespace CorviCode.Tui.Views;

public sealed class InputView : View
{
    /// <summary>TextField com interceptação: o App consome teclas globais/menu.</summary>
    private sealed class PromptField : TextField
    {
        public event Func<Key, bool>? Intercept;

        protected override bool OnKeyDown(Key key) =>
            Intercept?.Invoke(key) == true || base.OnKeyDown(key);
    }

    // Barra de destaque do prompt (GLYPHS.inputBar da TUI OpenTUI): sem ela,
    // o campo vazio sobre fundo sólido seria impossível de enxergar.
    private readonly Label _prompt = new()
    {
        Text = Cst.TuiText.InputPrompt,
        X = Pos.Absolute(0),
        Y = Pos.Absolute(0),
        Width = Dim.Absolute(1),
        Height = Dim.Fill()
    };

    private readonly PromptField _field = new()
    {
        X = Pos.Absolute(1),
        Y = Pos.Absolute(0),
        Width = Dim.Fill() - 1,
        Height = Dim.Fill(),
        CanFocus = true
    };

    public event EventHandler<string>? Submitted;

    public event EventHandler<string>? ValueChanged;

    /// <summary>Teclas globais do App; true consome a tecla (não chega ao campo).</summary>
    public event Func<Key, bool>? KeyIntercept
    {
        add => _field.Intercept += value;
        remove => _field.Intercept -= value;
    }

    public InputView()
    {
        // Na v2, SetFocus() num subview só funciona se TODA a cadeia de
        // SuperViews tiver CanFocus = true; sem isto o PromptField nunca
        // recebe foco (a navegação entrega o foco ao TextView do chat).
        CanFocus = true;
        TabStop = Terminal.Gui.ViewBase.TabBehavior.TabStop;
        Theme.ApplyAccent(_prompt);
        Theme.Apply(_field);
        _field.Accepted += (_, _) => Submit();
        _field.ValueChanged += (_, _) => ValueChanged?.Invoke(this, Value);
        Add(_prompt, _field);
    }

    public string Value => _field.Value ?? string.Empty;

    public string SelectedText => _field.SelectedText ?? string.Empty;

    public void Clear() => _field.Value = string.Empty;

    public void ClearSelection() => _field.ClearAllSelection();

    public void SetText(string text) => _field.Value = text;

    /// <summary>Coloca o foco no campo de prompt; false se a view ainda não estiver no app.</summary>
    public bool FocusField() => _field.SetFocus();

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