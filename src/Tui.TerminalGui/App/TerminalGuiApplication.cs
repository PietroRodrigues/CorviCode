// Bootstrap da TUI: compõe raiz, views, estado e ponte com o Core.
// Origem: estrutura do App.tsx da TUI OpenTUI, reimplementada na API v2
// (Application.Create + IRunnable + Accepted), sem Application.Init/Accept.
// Finalidade: orquestração fica aqui; as Views apenas renderizam.
using CorviCode.Tui.Services;
using CorviCode.Tui.State;
using CorviCode.Tui.Views;
using Terminal.Gui.App;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;

namespace CorviCode.Tui.App;

public sealed class TerminalGuiApplication(ITurnBridge bridge)
{
    private readonly SessionStore _store = new();
    private readonly TabBarView _tabBar = new();
    private readonly ChatView _chat = new();
    private readonly InputView _input = new();
    private readonly StatusBarView _status = new();
    private readonly CommandMenuView _menu = new();

    private SessionTabsState _tabs = SessionTabsState.Empty;
    private IApplication? _app;
    private CancellationTokenSource? _turn;
    private Window _root = null!;

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        Theme.EnsureRegistered();
        _app = Application.Create();

        BuildViews();
        WireEvents();
        RenderAll();

        try
        {
            // TODO(passos seguintes): foco inicial no campo de entrada quando a
            // navegação por teclado for ligada ao menu de comandos.
            await _app.RunAsync(_root, cancellationToken, OnError);
        }
        finally
        {
            _turn?.Cancel();
            _app.Dispose();
            _app = null;
        }
    }

    private static bool OnError(Exception exception)
    {
        Console.Error.WriteLine(exception);
        return true;
    }

    private void BuildViews()
    {
        _root = new Window
        {
            X = Pos.Absolute(0),
            Y = Pos.Absolute(0),
            Width = Dim.Fill(),
            Height = Dim.Fill(),
            BorderStyle = null,
            ShadowStyle = null
        };
        Theme.Apply(_root);

        _tabBar.X = Pos.Absolute(0);
        _tabBar.Y = Pos.Absolute(0);
        _tabBar.Width = Dim.Fill();
        _tabBar.Height = Dim.Absolute(1);
        Theme.Apply(_tabBar);

        _status.X = Pos.Absolute(0);
        _status.Y = Pos.AnchorEnd(1);
        _status.Width = Dim.Fill();
        _status.Height = Dim.Absolute(1);

        _input.X = Pos.Absolute(0);
        _input.Y = Pos.AnchorEnd(2);
        _input.Width = Dim.Fill();
        _input.Height = Dim.Absolute(1);

        _chat.X = Pos.Absolute(0);
        _chat.Y = Pos.Absolute(1);
        _chat.Width = Dim.Fill();
        _chat.Height = Dim.Fill(_input);

        // Menu sobreposto cobrindo a área do chat (z-order acima dos demais).
        _menu.X = Pos.Absolute(0);
        _menu.Y = Pos.Absolute(1);
        _menu.Width = Dim.Fill();
        _menu.Height = Dim.Fill(_input);

        // A ordem de adição define a z-order: o menu por último fica sobre os demais.
        _root.Add(_tabBar, _chat, _status, _input, _menu);

        var sessionId = Guid.NewGuid().ToString("D");
        _tabs = SessionTabs.CreateDraft(_tabs, sessionId);
    }

    private void WireEvents()
    {
        // Eventos de view e dispatch do próprio UI thread renderizam direto;
        // só o streaming em background atravessa InvokeFromBackground.
        _store.StateChanged += _ => RenderSession();
        _input.Submitted += OnSubmitted;
        _input.ValueChanged += OnInputValueChanged;
    }

    private void InvokeFromBackground(Action action)
    {
        // O streaming chega de thread pool: todo toque em view volta para a UI.
        if (_app is null)
        {
            action();
            return;
        }

        _app.Invoke(action);
    }

    private void OnSubmitted(object? sender, string text)
    {
        MaterializeDraftIfNeeded(text);

        var correlationId = Guid.NewGuid().ToString("D");
        _store.Dispatch(new SubmitAction(correlationId, text));
        _input.Clear();
        _ = RunTurnAsync(correlationId, text);
    }

    private void OnInputValueChanged(object? sender, string value)
    {
        // TODO(passos seguintes): ligar o menu de comandos ao filtro "/" com
        // navegação por teclado (a estrutura de render já existe em Views).
    }

    private async Task RunTurnAsync(string correlationId, string text)
    {
        _turn?.Cancel();
        var cts = new CancellationTokenSource();
        _turn = cts;

        try
        {
            await foreach (var chunk in bridge.StreamAsync(text, cts.Token))
            {
                if (chunk.Text.Length > 0)
                {
                    var delta = chunk.Text;
                    InvokeFromBackground(() => _store.Dispatch(new StreamDeltaAction(correlationId, delta)));
                }

                if (chunk.Done)
                {
                    break;
                }
            }

            InvokeFromBackground(() => _store.Dispatch(new StreamFinalAction(correlationId)));
        }
        catch (OperationCanceledException)
        {
            InvokeFromBackground(() => _store.Dispatch(new CancelAction(correlationId)));
        }
        catch (Exception exception)
        {
            InvokeFromBackground(() => _store.Dispatch(new SystemAction($"Erro no turno: {exception.Message}")));
            InvokeFromBackground(() => _store.Dispatch(new StreamFinalAction(correlationId)));
        }
        finally
        {
            cts.Dispose();
            if (ReferenceEquals(_turn, cts))
            {
                _turn = null;
            }
        }
    }

    private void MaterializeDraftIfNeeded(string text)
    {
        var activeId = _tabs.ActiveId;
        if (activeId is null || !_tabs.IsDraft(activeId) || _store.Messages.Count > 0)
        {
            return;
        }

        var title = text.Trim();
        if (title.Length > 48)
        {
            title = title[..48];
        }

        _tabs = SessionTabs.MaterializeDraft(_tabs, activeId, title);
        RenderTabs();
    }

    private void RenderAll()
    {
        RenderTabs();
        RenderSession();
    }

    private void RenderTabs() => _tabBar.SetTabs(_tabs);

    private void RenderSession()
    {
        _chat.SetMessages(_store.Messages);
        _status.Update(_store.State, _tabs.LabelOf(_tabs.ActiveId ?? string.Empty) ?? string.Empty);
    }
}