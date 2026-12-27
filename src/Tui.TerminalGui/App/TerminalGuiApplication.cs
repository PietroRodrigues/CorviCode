// Bootstrap da TUI: compõe raiz, views, estado e ponte com o Core in-process.
// Origem: estrutura do App.tsx da TUI OpenTUI, reimplementada na API v2
// (Application.Create + Init + IRunnable + Accepted), sem segundo processo.
// Finalidade: orquestração fica aqui; as Views apenas renderizam e o estado
// puro (State/) decide o que mudou.
using Contracts.Protocol;
using CorviCode.Tui.Services;
using CorviCode.Tui.State;
using CorviCode.Tui.Views;
using Harness.Configuration;
using Terminal.Gui.App;
using Terminal.Gui.Drivers;
using Terminal.Gui.Input;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;
using Cst = Contracts.Constants.Constants;

namespace CorviCode.Tui.App;

public sealed class TerminalGuiApplication(
    AgentTurnService turns,
    TuiEventSink sink,
    HostConfiguration configuration)
{
    private readonly Dictionary<string, SessionStore> _stores = new(StringComparer.Ordinal);
    private readonly Dictionary<string, SessionStore> _correlations = new(StringComparer.Ordinal);
    private readonly Dictionary<string, CancellationTokenSource> _turns = new(StringComparer.Ordinal);
    private readonly TabBarView _tabBar = new();
    private readonly ChatView _chat = new();
    private readonly InputView _input = new();
    private readonly StatusBarView _status = new();
    private readonly ApprovalView _approval = new();
    private readonly CommandMenuView _menuOverlay = new();

    private SessionTabsState _tabs = SessionTabsState.Empty;
    private CommandMenuState _menu = CommandMenuState.Closed;
    private PickerState _picker = PickerState.Closed;
    private IReadOnlyList<ModelListEntry> _lastModels = [];
    private IApplication? _app;
    private Timer? _thinkingTimer;
    private string _thinking = string.Empty;
    private int _thinkingFrame;
    private long _lastCtrlCMs;
    private bool _syncingInput;
    private bool _uiRunning;
    private Window _root = null!;

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        Theme.EnsureRegistered();
        _app = Application.Create();

        // Init materializa o driver: sem ele, RunAsync lança NotInitializedException.
        _app.Init();

        BuildViews();
        WireEvents();
        RenderAll();

        sink.Dispatcher = action => InvokeFromBackground(action);
        sink.ByCorrelation = correlationId =>
            _correlations.TryGetValue(correlationId, out var store) ? store : null;
        sink.BySession = sessionId =>
            _stores.TryGetValue(sessionId, out var store) ? store : null;

        // Carrega a sessão mais recente (se existir) ou inicia um rascunho.
        // Snapshot inicial antes do loop: com a UI ainda sem driver em execução,
        // os eventos são aplicados direto no estado.
        await LoadInitialSessionAsync();

        ConsoleCancelEventHandler onCancel = (_, eventArgs) =>
        {
            // Ctrl+C nunca encerra a TUI: no máximo interrompe o turno ativo.
            // Em terminais raw o atalho chega como tecla (HandleKey); este
            // handler é a rede de segurança para terminais cooked.
            eventArgs.Cancel = true;
            try
            {
                _ = turns.CancelAsync(_tabs.ActiveId, CancellationToken.None);
            }
            catch
            {
                // O sinal nunca derruba a UI.
            }
        };
        Console.CancelKeyPress += onCancel;

        // Indicador "pensando."/".."/"..." antes do primeiro token do turno
        // (paridade com chatIndicators.ts da TUI OpenTUI).
        _thinkingTimer = new Timer(
            OnThinkingTick,
            null,
            Cst.TuiLimits.ThinkingIntervalMilliseconds,
            Cst.TuiLimits.ThinkingIntervalMilliseconds);

        // SetFocus() antes do Begin()/RunAsync() não sobrevive à montagem da
        // hierarquia de navegação: garante o foco no prompt assim que a sessão
        // da view raiz é iniciada.
        _app.SessionBegun += OnSessionBegun;

        try
        {
            _uiRunning = true;
            await _app.RunAsync(_root, cancellationToken, OnError);
        }
        finally
        {
            _uiRunning = false;
            _thinkingTimer.Dispose();
            _thinkingTimer = null;
            _app.SessionBegun -= OnSessionBegun;
            Console.CancelKeyPress -= onCancel;

            foreach (var cts in _turns.Values)
            {
                cts.Cancel();
            }

            _ = turns.CancelAsync(null, CancellationToken.None);
            _app.Dispose();
            _app = null;
        }
    }

    private static bool OnError(Exception exception)
    {
        Console.Error.WriteLine(exception);
        return true;
    }

    private void OnSessionBegun(object? sender, Terminal.Gui.App.SessionTokenEventArgs _) =>
        _input.FocusField();

    private void OnThinkingTick(object? state)
    {
        if (!_uiRunning)
        {
            return;
        }

        var store = ActiveStore;
        var thinking = store.State.Busy &&
                       store.State.Messages is { Count: > 0 } messages &&
                       messages[^1] is { Role: ChatRole.Assistant, Streaming: true, Text.Length: 0 }
            ? new string('.', (_thinkingFrame++ % 3) + 1)
            : string.Empty;

        if (thinking == _thinking)
        {
            return;
        }

        _thinking = thinking;
        InvokeFromBackground(RenderSession);
    }

    private void BuildViews()
    {
        _root = new Window
        {
            BorderStyle = null,
            ShadowStyle = null
        };

        TerminalGuiLayout.Apply(
            _root, _tabBar, _chat, _input, _status, _approval, _menuOverlay);

        _input.FocusField();
    }

    private void WireEvents()
    {
        _input.Submitted += OnSubmitted;
        _input.ValueChanged += OnInputValueChanged;
        _input.KeyIntercept += HandleKey;
        _input.DesiredHeightChanged += (_, height) =>
        {
            if (_root is not null)
            {
                TerminalGuiLayout.UpdateInputLayout(
                    _root, _input, _status, _approval, height);
            }
        };
        _tabBar.TabClicked += (_, index) => ActivateTabAt(index);
        _tabBar.TabCloseClicked += (_, index) => CloseTabAt(index);
        _tabBar.NewTabClicked += (_, _) => NewTab();
        _approval.DecisionClicked += (_, approved) => DecideCurrent(approved);
        _chat.JumpToLatestClicked += (_, _) => _chat.ScrollToBottom();
    }

    private void InvokeFromBackground(Action action)
    {
        // O streaming chega de thread pool: todo toque em view volta para a UI.
        // Antes do loop (ou sem app) a ação roda direto: não há driver disputando.
        if (!_uiRunning || _app is null)
        {
            action();
            return;
        }

        _app.Invoke(action);
    }

    private void DispatchToStore(SessionStore store, SessionAction action) =>
        InvokeFromBackground(() => store.Dispatch(action));

    // ---------------------------------------------------------------- teclado

    private bool HandleKey(Key key)
    {
        // Ctrl+C nunca encerra a TUI: copia seleção, cancela turno ou avisa.
        if (Matches(key, Key.C.WithCtrl))
        {
            HandleCtrlC();
            return true;
        }

        if (Matches(key, Key.P.WithCtrl))
        {
            _input.FocusField();
            return true;
        }

        if (_picker.Open)
        {
            return HandlePickerKey(key);
        }

        if (_menu.Open)
        {
            return HandleMenuKey(key);
        }

        if (Matches(key, Key.T.WithCtrl))
        {
            NewTab();
            return true;
        }

        if (Matches(key, Key.W.WithCtrl))
        {
            CloseTab();
            return true;
        }

        if (Matches(key, Key.O.WithCtrl))
        {
            _ = OpenSessionPickerAsync();
            return true;
        }

        if (Matches(key, Key.Y.WithCtrl))
        {
            CopySessionId();
            return true;
        }

        if (Matches(key, Key.V.WithCtrl))
        {
            PasteFromClipboard();
            return true;
        }

        if (Matches(key, Key.L.WithCtrl))
        {
            _ = ClearContextAsync();
            return true;
        }

        if (CtrlOf(key) && key.KeyCode == KeyCode.PageDown)
        {
            CycleTab(1);
            return true;
        }

        if (CtrlOf(key) && key.KeyCode == KeyCode.PageUp)
        {
            CycleTab(-1);
            return true;
        }

        if (Matches(key, Key.End.WithCtrl))
        {
            _chat.ScrollToBottom();
            return true;
        }

        if (!CtrlOf(key) && !AltOf(key) && key.KeyCode == KeyCode.PageUp)
        {
            _chat.ScrollUp(10);
            return true;
        }

        if (!CtrlOf(key) && !AltOf(key) && key.KeyCode == KeyCode.PageDown)
        {
            _chat.ScrollDown(10);
            return true;
        }

        if (!CtrlOf(key) && !AltOf(key) && key == Key.Enter)
        {
            _input.SubmitCurrent();
            return true;
        }

        if ((CtrlOf(key) || Matches(key, Key.Enter.WithShift)) && key.KeyCode == KeyCode.Enter)
        {
            _input.InsertNewLine();
            return true;
        }

        if (AltOf(key) && key.KeyCode is >= KeyCode.D1 and <= KeyCode.D9)
        {
            ActivateTabAt((int)(key.KeyCode - KeyCode.D1));
            return true;
        }

        if (!CtrlOf(key) && !AltOf(key) &&
            ActiveStore.State.PendingToolRequest is not null)
        {
            var grapheme = key.AsGrapheme;
            if (grapheme is "y" or "Y")
            {
                DecideCurrent(true);
                return true;
            }

            if (grapheme is "n" or "N")
            {
                DecideCurrent(false);
                return true;
            }
        }

        if (key == Key.Esc)
        {
            if (ActiveStore.State.PendingToolRequest is not null)
            {
                DecideCurrent(false);
            }
            else if (ActiveStore.State.Busy)
            {
                CancelCurrentTurn();
            }

            return true;
        }

        // "/" em campo vazio abre o menu de comandos.
        if (!CtrlOf(key) && !AltOf(key) &&
            key.AsGrapheme == Cst.TuiText.Slash && _input.Value.Length == 0)
        {
            OpenMenu();
            return true;
        }

        // O foco nunca sai do prompt nesta TUI.
        if (key == Key.Tab)
        {
            return true;
        }

        return false;
    }

    private bool HandleMenuKey(Key key)
    {
        if (key == Key.CursorUp)
        {
            MenuMove(-1);
            return true;
        }

        if (key == Key.CursorDown)
        {
            MenuMove(1);
            return true;
        }

        if (key == Key.Enter || key == Key.CursorRight)
        {
            if (TryRunSlashCommand(_input.Value))
            {
                return true;
            }

            MenuEnter();
            return true;
        }

        if (key == Key.Esc || key == Key.CursorLeft)
        {
            MenuEscape();
            return true;
        }

        if (key == Key.Backspace && _input.Value.Length <= Cst.TuiText.Slash.Length)
        {
            CloseMenu();
            return true;
        }

        if (key == Key.Tab || key == Key.Home || key == Key.End ||
            key == Key.Delete || key == Key.PageUp || key == Key.PageDown)
        {
            return true;
        }

        // Demais teclas (caracteres) seguem para o campo; o ValueChanged
        // sincroniza o filtro do menu, como na TUI OpenTUI.
        return false;
    }

    private bool HandlePickerKey(Key key)
    {
        if (key == Key.CursorUp)
        {
            _picker = _picker.Moved(-1);
            RenderPicker();
            return true;
        }

        if (key == Key.CursorDown)
        {
            _picker = _picker.Moved(1);
            RenderPicker();
            return true;
        }

        if (key == Key.Enter)
        {
            PickCurrent();
            return true;
        }

        if (key == Key.Esc)
        {
            ClosePicker();
            return true;
        }

        if (key == Key.Backspace)
        {
            var query = _picker.Query.Length > 0
                ? _picker.Query[..^1]
                : string.Empty;
            _picker = _picker.WithQuery(query);
            RenderPicker();
            return true;
        }

        if (CtrlOf(key) || AltOf(key) || key == Key.Tab)
        {
            return true;
        }

        var grapheme = key.AsGrapheme;
        if (!string.IsNullOrEmpty(grapheme) && grapheme.Length == 1 &&
            !char.IsControl(grapheme[0]))
        {
            _picker = _picker.WithQuery(_picker.Query + grapheme);
            RenderPicker();
        }

        return true;
    }

    // Comparação tolerante: o driver pode codificar modificadores como
    // máscara interna (WithCtrl) ou como ModifierKey.
    private static bool Matches(Key key, Key target)
    {
        if (key == target)
        {
            return true;
        }

        return key.KeyCode == target.KeyCode &&
               CtrlOf(key) == CtrlOf(target) &&
               AltOf(key) == AltOf(target);
    }

    private static bool CtrlOf(Key key) =>
        key.IsCtrl ||
        key.ModifierKey is ModifierKey.Ctrl or ModifierKey.LeftCtrl or ModifierKey.RightCtrl;

    private static bool AltOf(Key key) =>
        key.IsAlt ||
        key.ModifierKey is ModifierKey.Alt or ModifierKey.LeftAlt or
            ModifierKey.RightAlt or ModifierKey.AltGr;

    // ---------------------------------------------------------------- turnos

    private void OnSubmitted(object? sender, string text)
    {
        if (_menu.Open || _picker.Open)
        {
            return;
        }

        if (TryRunSlashCommand(text))
        {
            return;
        }

        var store = ActiveStore;

        // Paridade com a TUI TS: prompt durante turno ativo é ignorado.
        if (store.Busy)
        {
            _input.Clear();
            return;
        }

        MaterializeDraftIfNeeded(text);

        if (_tabs.ActiveId is not { } sessionId)
        {
            return;
        }

        var correlationId = Guid.NewGuid().ToString("D");
        var cts = new CancellationTokenSource();
        _correlations[correlationId] = store;
        _turns[correlationId] = cts;
        store.Dispatch(new SubmitAction(
            correlationId, text, DateTimeOffset.UtcNow.UtcTicks));
        _input.Clear();
        _ = RunTurnAsync(sessionId, store, correlationId, text, cts);
    }

    /// <summary>Comandos digitados diretamente no prompt (/sair, /exit, /model).</summary>
    private bool TryRunSlashCommand(string raw)
    {
        if (_menu.Path.Count != 0)
        {
            return false;
        }

        var text = raw.Trim();
        if (text.Equals("/sair", StringComparison.OrdinalIgnoreCase) ||
            text.Equals("/exit", StringComparison.OrdinalIgnoreCase))
        {
            CloseMenu();
            _app?.RequestStop();
            return true;
        }

        if (text.Equals(Cst.TuiText.ModelCommand, StringComparison.OrdinalIgnoreCase))
        {
            CloseMenu();
            _ = OpenModelPickerAsync();
            return true;
        }

        if (text.StartsWith(Cst.TuiText.ModelCommand + " ", StringComparison.OrdinalIgnoreCase))
        {
            CloseMenu();
            HandleModelCommandArgument(
                text[(Cst.TuiText.ModelCommand.Length + 1)..].Trim());
            return true;
        }

        return false;
    }

    private void HandleModelCommandArgument(string argument)
    {
        if (argument.Length == 0)
        {
            _ = OpenModelPickerAsync();
            return;
        }

        if (_lastModels.Count == 0)
        {
            DispatchToStore(ActiveStore, new SystemAction(Cst.TuiText.ModelCommandHint));
            return;
        }

        if (int.TryParse(argument, out var index))
        {
            if (index < 1 || index > _lastModels.Count)
            {
                DispatchToStore(ActiveStore, new SystemAction(Cst.TuiText.ModelIndexOutOfRange));
                return;
            }

            _ = SwitchModelAsync(_lastModels[index - 1].Name);
            return;
        }

        var target = _lastModels.FirstOrDefault(model =>
            string.Equals(model.Name, argument, StringComparison.OrdinalIgnoreCase));
        if (target is null)
        {
            DispatchToStore(ActiveStore, new SystemAction(Cst.TuiText.ModelNotFound));
            return;
        }

        _ = SwitchModelAsync(target.Name);
    }

    private async Task RunTurnAsync(
        string sessionId,
        SessionStore store,
        string correlationId,
        string text,
        CancellationTokenSource cts)
    {
        try
        {
            await turns.RunTurnAsync(sessionId, text, correlationId, cts.Token);
        }
        catch (OperationCanceledException)
        {
            // Rede de segurança: se o cancelamento aconteceu na fila do gate o
            // orquestrador não publica final; o marcador ainda precisa fechar
            // a bolha (Finish ignora final duplicado).
            DispatchToStore(store, new StreamFinalAction(
                correlationId, DateTimeOffset.UtcNow.UtcTicks));
        }
        catch (Exception exception)
        {
            DispatchToStore(store, new ErrorAction(
                correlationId, ErrorCodes.Internal, exception.Message));
            DispatchToStore(store, new StreamFinalAction(
                correlationId, DateTimeOffset.UtcNow.UtcTicks));
        }
        finally
        {
            _correlations.Remove(correlationId);
            _turns.Remove(correlationId, out _);
            cts.Dispose();
        }
    }

    /// <summary>Ação do Ctrl+C (paridade 1:1 com <c>ctrlC.ts</c> do legado OpenTUI).</summary>
    internal enum CtrlCAction
    {
        None,
        Copy,
        Cancel
    }

    /// <summary>
    /// Decisão pura do Ctrl+C (testável sem UI — paridade com
    /// <c>ctrlCAction</c> do legado): seleção de tela (chat) tem prioridade
    /// sobre a seleção do input; sem seleção, cancela se busy; senão, nada.
    /// </summary>
    internal static CtrlCAction EvaluateCtrlC(string? screenText, string? inputText, bool busy) =>
        !string.IsNullOrWhiteSpace(screenText) || !string.IsNullOrWhiteSpace(inputText)
            ? CtrlCAction.Copy
            : busy ? CtrlCAction.Cancel : CtrlCAction.None;

    /// <summary>
    /// Ctrl+C: copia a seleção de tela (chat, clique + arrasto do mouse) ou
    /// a do prompt; cancela o turno ativo ou avisa. Nunca encerra a TUI
    /// (paridade com handleCtrlC/ctrlC.ts do legado: screen > input > cancel
    /// > none, com debounce e clearSelection apenas após cópia com sucesso).
    /// </summary>
    private void HandleCtrlC()
    {
        var now = Environment.TickCount64;
        if (now - _lastCtrlCMs < Cst.TuiLimits.CtrlCDebounceMilliseconds)
        {
            return;
        }

        _lastCtrlCMs = now;
        var store = ActiveStore;

        // Leitura espelha o handleCtrlC do legado: renderer.getSelection()
        // (aqui: seleção do ChatView) e inputRef.getSelectedText() (aqui:
        // seleção do TextView do prompt).
        var screenText = _chat.SelectedText;
        var inputText = _input.SelectedText;

        switch (EvaluateCtrlC(screenText, inputText, store.Busy))
        {
            case CtrlCAction.Copy:
                var text = !string.IsNullOrWhiteSpace(screenText) ? screenText : inputText;
                if (TryCopyToClipboard(text, store))
                {
                    // Paridade com renderer.clearSelection(): a seleção só é
                    // liberada quando a escrita no clipboard funcionou.
                    if (!string.IsNullOrWhiteSpace(screenText))
                    {
                        _chat.ClearSelection();
                    }
                    else
                    {
                        _input.ClearSelection();
                    }

                    store.Dispatch(new StatusAction(Cst.TuiText.CopiedSelection));
                }

                return;

            case CtrlCAction.Cancel:
                CancelCurrentTurn(notice: true);
                return;

            default:
                store.Dispatch(new StatusAction(Cst.TuiText.NoTurnRunning));
                return;
        }
    }

    private void CancelCurrentTurn(bool notice = false)
    {
        var store = ActiveStore;
        if (store.ActiveRequest is not { } correlationId)
        {
            return;
        }

        if (_turns.TryGetValue(correlationId, out var cts))
        {
            cts.Cancel();
        }

        store.Dispatch(new CancelAction(correlationId));
        if (notice)
        {
            store.Dispatch(new StatusAction(Cst.TuiText.TurnCancelled));
        }
    }

    private async Task InitializeActiveTabAsync()
    {
        if (_tabs.ActiveId is not { } sessionId)
        {
            return;
        }

        await InitializeSessionAsync(sessionId);
    }

    private async Task InitializeSessionAsync(string sessionId)
    {
        var store = StoreFor(sessionId);
        var correlationId = Guid.NewGuid().ToString("D");
        _correlations[correlationId] = store;
        DispatchToStore(store, new StatusAction(Cst.TuiStatus.LoadingSession));
        try
        {
            await turns.InitializeAsync(sessionId, correlationId, CancellationToken.None);
        }
        catch (Exception exception)
        {
            DispatchToStore(store, new ErrorAction(
                correlationId, ErrorCodes.SessionFailure,
                $"{Cst.TuiText.SessionLoadFailed} ({exception.Message})"));
        }
        finally
        {
            _correlations.Remove(correlationId);
        }
    }

    private async Task ClearContextAsync()
    {
        if (_tabs.ActiveId is not { } sessionId)
        {
            return;
        }

        var store = ActiveStore;
        var correlationId = Guid.NewGuid().ToString("D");
        _correlations[correlationId] = store;
        store.Dispatch(new ClearAction());
        try
        {
            await turns.ClearAsync(sessionId, correlationId, CancellationToken.None);
        }
        catch (Exception exception)
        {
            DispatchToStore(store, new ErrorAction(
                correlationId, ErrorCodes.Internal, exception.Message));
        }
        finally
        {
            _correlations.Remove(correlationId);
        }
    }

    private async Task SwitchModelAsync(string model)
    {
        if (_tabs.ActiveId is not { } sessionId)
        {
            return;
        }

        var store = ActiveStore;
        var correlationId = Guid.NewGuid().ToString("D");
        _correlations[correlationId] = store;
        try
        {
            await turns.SwitchModelAsync(sessionId, model, correlationId, CancellationToken.None);
            DispatchToStore(store, new StatusAction(string.Format(
                Cst.TuiText.ModelActiveNoticeTemplate,
                model)));
        }
        catch (Exception exception)
        {
            DispatchToStore(store, new ErrorAction(
                correlationId, ErrorCodes.Internal, exception.Message));
        }
        finally
        {
            _correlations.Remove(correlationId);
        }
    }

    private async Task DeleteSessionAsync(string sessionId)
    {
        try
        {
            await turns.DeleteSessionAsync(sessionId, CancellationToken.None);
        }
        catch
        {
            // A aba já saiu da view; falha de exclusão no host não trava a UI.
        }
    }

    private void DecideCurrent(bool approved)
    {
        if (ActiveStore.State.PendingToolRequest is not { } pending)
        {
            return;
        }

        turns.Decide(pending.Id, approved);
        ActiveStore.Dispatch(new DecisionAction(pending.Id));
    }

    /// <summary>
    /// Escreve texto no clipboard do sistema operacional (IApplication.Clipboard).
    /// Fallback seguro: sem driver/clipboard suportado -> ClipboardUnavailable;
    /// falha na escrita -> CopyFailed. Nunca lança.
    /// </summary>
    private bool TryCopyToClipboard(string text, SessionStore store)
    {
        var clipboard = _app?.Clipboard;
        if (clipboard is null || !clipboard.IsSupported)
        {
            store.Dispatch(new StatusAction(Cst.TuiText.ClipboardUnavailable));
            return false;
        }

        if (!clipboard.TrySetClipboardData(text))
        {
            store.Dispatch(new StatusAction(Cst.TuiText.CopyFailed));
            return false;
        }

        return true;
    }

    /// <summary>
    /// Ctrl+V: lê o clipboard do sistema operacional e cola no prompt
    /// (substituindo a seleção atual). Fallback seguro com mensagem própria
    /// quando o clipboard não existe ou está vazio.
    /// </summary>
    private void PasteFromClipboard()
    {
        var clipboard = _app?.Clipboard;
        if (clipboard is null || !clipboard.IsSupported)
        {
            ActiveStore.Dispatch(new StatusAction(Cst.TuiText.ClipboardUnavailable));
            return;
        }

        if (!clipboard.TryGetClipboardData(out var text) || string.IsNullOrEmpty(text))
        {
            ActiveStore.Dispatch(new StatusAction(Cst.TuiText.PasteFailed));
            return;
        }

        _input.Paste(text);
    }

    /// <summary>Ctrl+Y: escreve o ID curto da sessão ativa no clipboard.</summary>
    private void CopySessionId()
    {
        if (_tabs.ActiveId is not { } sessionId)
        {
            return;
        }

        var store = ActiveStore;
        if (TryCopyToClipboard(sessionId, store))
        {
            store.Dispatch(new StatusAction(string.Format(
                Cst.TuiText.CopiedTemplate,
                SessionTabs.ShortSessionId(sessionId))));
        }
    }

    // ------------------------------------------------------------------- menu

    private void OnInputValueChanged(object? sender, string value)
    {
        if (_syncingInput || !_menu.Open || _picker.Open)
        {
            return;
        }

        var query = value.StartsWith(Cst.TuiText.Slash, StringComparison.Ordinal)
            ? value[Cst.TuiText.Slash.Length..]
            : value;
        _menu = CommandMenu.Reduce(_menu, new MenuQueryAction(query));
        RenderMenu();
    }

    private void OpenMenu()
    {
        _menu = CommandMenu.Reduce(_menu, new MenuOpenAction());
        SetInputSlash();
        RenderMenu();
    }

    private void CloseMenu()
    {
        _menu = CommandMenuState.Closed;
        _menuOverlay.Visible = false;
        _input.Clear();
        _input.FocusField();
    }

    private void SetInputSlash()
    {
        _syncingInput = true;
        _input.SetText(Cst.TuiText.Slash);
        _syncingInput = false;
    }

    private void MenuMove(int delta)
    {
        _menu = CommandMenu.Reduce(_menu, new MenuMoveAction(delta));
        RenderMenu();
    }

    private void MenuEnter()
    {
        var before = _menu;
        _menu = CommandMenu.Reduce(_menu, new MenuEnterAction());

        if (_menu.Open)
        {
            RenderMenu();
            if (!CommandMenu.SamePath(before, _menu))
            {
                // Desceu de nível: o filtro recomeça e o campo volta a "/".
                SetInputSlash();
            }

            return;
        }

        ConsumeMenuPending();
    }

    private void MenuEscape()
    {
        _menu = CommandMenu.Reduce(_menu, new MenuEscapeAction());
        if (!_menu.Open)
        {
            CloseMenu();
            return;
        }

        RenderMenu();
        SetInputSlash();
    }

    private void ConsumeMenuPending()
    {
        var pending = _menu;
        CloseMenu();

        switch (pending.PendingAction)
        {
            case MenuActionKind.NewSession:
                NewTab();
                break;
            case MenuActionKind.OpenSession:
                _ = OpenSessionPickerAsync();
                break;
            case MenuActionKind.ClearContext:
                _ = ClearContextAsync();
                break;
            case MenuActionKind.Quit:
                _app?.RequestStop();
                break;
            case MenuActionKind.SetDefaultModel:
                ShowInfo(string.Format(
                    Cst.TuiText.DefaultModelInfoTemplate, turns.DefaultModel));
                break;
        }

        if (pending.PendingSelection != MenuSelectionSource.None)
        {
            OpenSelectionPicker(pending.PendingSelection);
        }
        else if (pending.PendingInfo.Length > 0)
        {
            ShowInfo(ResolveInfo(pending.PendingInfo));
        }
    }

    private string ResolveInfo(string segment) => segment switch
    {
        "params" => string.Format(
            Cst.TuiText.ModelParamInfoTemplate,
            configuration.Ollama.NumCtx,
            turns.DefaultModel),
        "default" => string.Format(
            Cst.TuiText.DefaultModelInfoTemplate, turns.DefaultModel),
        "connect" or "status" => string.Format(
            Cst.TuiText.ProviderStatusTemplate, configuration.Ollama.BaseUrl),
        "pull" => Cst.TuiText.PullInfo,
        "endpoint" => string.Format(
            Cst.TuiText.EndpointInfoTemplate, configuration.Ollama.BaseUrl),
        "subagents" => Cst.TuiText.SubagentsInfo,
        "rename" => Cst.TuiText.RenameInfo,
        "compact" => Cst.TuiText.CompactInfo,
        "fork" => Cst.TuiText.ForkInfo,
        "prompt" => Cst.TuiText.AgentPromptInfo,
        "permissions" => Cst.TuiText.ToolSafetyInfo,
        "steps" => string.Format(
            Cst.TuiText.AgentStepsTemplate, Cst.Limits.MaxToolIterations),
        "density" => Cst.TuiText.HudDensityInfo,
        "help" => Cst.TuiText.KeymapInfo,
        "backend" => string.Format(
            Cst.TuiText.BackendInfoTemplate, configuration.Workspace),
        "logs" => string.Format(
            Cst.TuiText.LogsInfoTemplate, configuration.LogPath),
        "context" => string.Format(
            Cst.TuiText.ContextInfoTemplate,
            ActiveStore.State.Context.Used,
            ActiveStore.State.Context.Limit,
            ActiveStore.State.Context.Percent),
        _ => Cst.TuiText.MenuNoMatches
    };

    private void OpenSelectionPicker(MenuSelectionSource source)
    {
        switch (source)
        {
            case MenuSelectionSource.LocalModels:
                _ = OpenModelPickerAsync();
                break;
            case MenuSelectionSource.Agents:
                ShowStaticPicker(Cst.TuiMenu.AgentsRoot,
                [
                    new PickerItem(
                        configuration.Agent.AgentName,
                        configuration.Agent.AgentName,
                        Cst.TuiText.ActiveMarker)
                ]);
                break;
            case MenuSelectionSource.Providers:
                ShowStaticPicker(Cst.TuiMenu.Providers,
                [
                    new PickerItem(
                        Cst.Providers.Ollama,
                        Cst.TuiText.ProviderLocalLabel,
                        Cst.TuiText.ActiveMarker)
                ]);
                break;
            case MenuSelectionSource.Appearances:
                ShowStaticPicker(Cst.TuiMenu.ThemeAppearance,
                [
                    new PickerItem("dark", Cst.TuiText.AppearanceDark, Cst.TuiText.ActiveMarker)
                ]);
                break;
        }
    }

    private void ShowStaticPicker(
        string title,
        IReadOnlyList<PickerItem> items)
    {
        _input.Clear();
        _picker = PickerState.OpenWith(title, PickerKind.Static, items);
        RenderPicker();
    }

    private void ShowInfo(string text)
    {
        _input.Clear();
        var lines = text.Split('\n');
        var items = new List<PickerItem>();
        for (var index = 0; index < lines.Length; index++)
        {
            items.Add(new PickerItem(index.ToString(), lines[index], string.Empty));
        }

        _picker = PickerState.OpenWith(Cst.TuiText.InfoTitle, PickerKind.Info, items);
        RenderPicker();
    }

    private void RenderMenu()
    {
        var items = new List<CommandMenuItem>();
        foreach (var node in CommandMenu.ResolveChildren(_menu))
        {
            items.Add(new CommandMenuItem(
                node.Segment, node.Command, node.Label, MenuRightFor(node)));
        }

        var index = Math.Min(_menu.Index, Math.Max(items.Count - 1, 0));
        _menuOverlay.Render(
            Cst.TuiText.MenuTitle,
            CommandMenu.PathLabel(_menu),
            items,
            index,
            Cst.TuiText.MenuFooter,
            _menu.Query);
        _menuOverlay.Visible = _menu.Open;
    }

    private string MenuRightFor(CommandNode node) =>
        node.Kind == MenuNodeKind.Selection && node.Source == MenuSelectionSource.LocalModels
            ? CurrentModelLabel()
            : node.Command;

    private string CurrentModelLabel()
    {
        var model = ActiveStore.State.Session.Model;
        return model == Cst.TuiText.Ellipsis ? string.Empty : model;
    }

    // ----------------------------------------------------------------- picker

    private async Task OpenSessionPickerAsync()
    {
        IReadOnlyList<PickerItem> items;
        try
        {
            var sessions = await turns.ListSessionsAsync(CancellationToken.None);
            items =
            [
                .. sessions
                    .OrderByDescending(session => session.UpdatedAt)
                    .Select(session => new PickerItem(
                        session.Id,
                        string.IsNullOrWhiteSpace(session.Title)
                            ? SessionTabs.ShortSessionId(session.Id)
                            : session.Title,
                        FormatSessionDetail(session.Model, session.UpdatedAt)))
            ];
        }
        catch (Exception exception)
        {
            DispatchToStore(ActiveStore, new ErrorAction(
                string.Empty, ErrorCodes.SessionFailure, exception.Message));
            return;
        }

        if (items.Count == 0)
        {
            DispatchToStore(ActiveStore, new SystemAction(Cst.TuiText.NoSavedSessions));
            return;
        }

        InvokeFromBackground(() =>
        {
            _input.Clear();
            _picker = PickerState.OpenWith(
                Cst.TuiText.SessionPickerTitle, PickerKind.Sessions, items);
            RenderPicker();
        });
    }

    private async Task OpenModelPickerAsync()
    {
        IReadOnlyList<PickerItem> items;
        DispatchToStore(ActiveStore, new StatusAction(Cst.TuiText.ModelLoading));
        try
        {
            var models = await turns.ListModelsAsync(_tabs.ActiveId, CancellationToken.None);
            _lastModels = models;
            items =
            [
                .. models.Select(model => new PickerItem(
                    model.Name,
                    model.Name,
                    FormatModelDetail(model)))
            ];
        }
        catch (Exception exception)
        {
            DispatchToStore(ActiveStore, new SystemAction(
                $"{Cst.TuiText.ModelPickerUnavailable} ({exception.Message})"));
            return;
        }

        if (items.Count == 0)
        {
            DispatchToStore(ActiveStore, new SystemAction(Cst.TuiText.ModelPickerEmpty));
            return;
        }

        InvokeFromBackground(() =>
        {
            _input.Clear();
            _picker = PickerState.OpenWith(
                Cst.TuiText.ModelPickerTitle, PickerKind.Models, items);
            RenderPicker();
        });
    }

    private static string FormatModelDetail(ModelListEntry model)
    {
        var parts = new List<string>();
        if (model.SizeBytes is { } bytes && bytes > 0)
        {
            parts.Add($"{bytes / (1024.0 * 1024.0 * 1024.0):0.0} GB");
        }

        if (!string.IsNullOrWhiteSpace(model.Quantization))
        {
            parts.Add(model.Quantization);
        }

        if (model.Active)
        {
            parts.Insert(0, Cst.TuiText.ActiveMarker);
        }

        return string.Join(Cst.TuiText.Separator, parts);
    }

    private static string FormatSessionDetail(string model, string updatedAt)
    {
        var parts = new List<string>();
        if (DateTimeOffset.TryParse(updatedAt, out var timestamp))
        {
            parts.Add(timestamp.ToString("yyyy-MM-dd HH:mm:ss"));
        }

        if (!string.IsNullOrWhiteSpace(model))
        {
            parts.Add(model);
        }

        return string.Join(Cst.TuiText.Separator, parts);
    }

    private void PickCurrent()
    {
        var item = _picker.Current;
        if (item is null)
        {
            ClosePicker();
            return;
        }

        var kind = _picker.Kind;
        ClosePicker();

        switch (kind)
        {
            case PickerKind.Sessions:
                OpenSessionTab(item.Id, item.Label);
                break;
            case PickerKind.Models:
                _ = SwitchModelAsync(item.Id);
                break;
        }
    }

    private void ClosePicker()
    {
        _picker = PickerState.Closed;
        _menuOverlay.Visible = false;
        _input.FocusField();
    }

    private void RenderPicker()
    {
        var items = _picker.VisibleItems;
        var index = Math.Min(_picker.Index, Math.Max(items.Count - 1, 0));
        var footer = _picker.Kind == PickerKind.Models
            ? Cst.TuiText.ModelPickerFooter
            : Cst.TuiText.PickerFooter;
        _menuOverlay.Render(
            _picker.Title,
            string.Empty,
            [.. items.Select(item =>
                new CommandMenuItem(item.Id, string.Empty, item.Label, item.Right))],
            index,
            footer,
            _picker.Query);
        _menuOverlay.Visible = _picker.Open;
    }

    // ------------------------------------------------------------------- abas

    private void NewTab()
    {
        // Paridade com a TUI TS: rascunho vazio é descartado ao abrir nova aba.
        if (_tabs.ActiveId is { } active &&
            _tabs.IsDraft(active) &&
            ActiveStore.Messages.Count == 0)
        {
            RemoveTab(active);
        }

        NewDraftTab();
    }

    private void CloseTab()
    {
        if (_tabs.ActiveId is not { } sessionId)
        {
            return;
        }

        CloseTabById(sessionId);
    }

    private void CloseTabAt(int index)
    {
        if (index < 0 || index >= _tabs.Tabs.Count)
        {
            return;
        }

        CloseTabById(_tabs.TabAt(index));
    }

    private void CloseTabById(string sessionId)
    {
        if (!_tabs.IsDraft(sessionId))
        {
            // Paridade com a TUI TS: fechar aba de sessão salva a remove do host.
            _ = DeleteSessionAsync(sessionId);
        }

        RemoveTab(sessionId);

        if (_tabs.ActiveId is null)
        {
            NewDraftTab();
            return;
        }

        RenderTabs();
        RenderSession();
        _input.FocusField();
    }

    private void CycleTab(int delta)
    {
        var count = _tabs.Tabs.Count;
        if (count <= 1 || _tabs.ActiveId is not { } active)
        {
            return;
        }

        var current = _tabs.Tabs.IndexOf(active);
        ActivateTabAt(((current + delta) % count + count) % count);
    }

    private void ActivateTabAt(int index)
    {
        if (index < 0 || index >= _tabs.Tabs.Count)
        {
            return;
        }

        if (_tabs.ActiveId == _tabs.TabAt(index))
        {
            return;
        }

        _tabs = SessionTabs.Activate(_tabs, _tabs.TabAt(index));
        RenderTabs();
        RenderSession();
        _ = InitializeActiveTabAsync();
        _input.FocusField();
    }

    private void OpenSessionTab(string sessionId, string label)
    {
        _tabs = SessionTabs.OpenSession(_tabs, sessionId, label);
        StoreFor(sessionId);
        RenderTabs();
        RenderSession();
        _ = InitializeSessionAsync(sessionId);
        _input.FocusField();
    }

    private async Task LoadInitialSessionAsync()
    {
        try
        {
            var sessions = await turns.ListSessionsAsync(CancellationToken.None);
            var latest = sessions.OrderByDescending(session => session.UpdatedAt).FirstOrDefault();
            if (latest is not null)
            {
                var label = string.IsNullOrWhiteSpace(latest.Title)
                    ? SessionTabs.ShortSessionId(latest.Id)
                    : latest.Title;
                _tabs = SessionTabs.OpenSession(_tabs, latest.Id, label);
                StoreFor(latest.Id);
                RenderTabs();
                RenderSession();
                await InitializeSessionAsync(latest.Id);
                return;
            }
        }
        catch (Exception exception)
        {
            var sessionId = Guid.NewGuid().ToString("D");
            _tabs = SessionTabs.CreateDraft(_tabs, sessionId, Cst.TuiText.NewSessionLabel);
            var store = StoreFor(sessionId);
            RenderTabs();
            RenderSession();
            DispatchToStore(store, new ErrorAction(string.Empty, ErrorCodes.SessionFailure, exception.Message));
            return;
        }

        NewDraftTab();
    }

    private void NewDraftTab()
    {
        var sessionId = Guid.NewGuid().ToString("D");
        _tabs = SessionTabs.CreateDraft(_tabs, sessionId, Cst.TuiText.NewSessionLabel);
        StoreFor(sessionId);
        RenderTabs();
        RenderSession();
        _input.Clear();
        _input.FocusField();
    }

    private void RemoveTab(string sessionId)
    {
        _tabs = SessionTabs.Close(_tabs, sessionId);
        _stores.Remove(sessionId, out _);
    }

    private void MaterializeDraftIfNeeded(string text)
    {
        var activeId = _tabs.ActiveId;
        if (activeId is null || !_tabs.IsDraft(activeId) || ActiveStore.Messages.Count > 0)
        {
            return;
        }

        var title = text.Trim();
        if (title.Length > Cst.TuiLimits.DraftTitleChars)
        {
            title = title[..Cst.TuiLimits.DraftTitleChars];
        }

        _tabs = SessionTabs.MaterializeDraft(_tabs, activeId, title);
        RenderTabs();
    }

    // ----------------------------------------------------------------- stores

    private SessionStore StoreFor(string sessionId)
    {
        if (_stores.TryGetValue(sessionId, out var existing))
        {
            return existing;
        }

        var store = new SessionStore();
        _stores[sessionId] = store;
        store.StateChanged += _ => InvokeFromBackground(RenderSession);
        return store;
    }

    private SessionStore ActiveStore => StoreFor(_tabs.ActiveId ?? string.Empty);

    // ----------------------------------------------------------------- render

    private void RenderAll()
    {
        RenderTabs();
        RenderSession();
    }

    private void RenderTabs() => _tabBar.SetTabs(_tabs);

    private void RenderSession()
    {
        var state = ActiveStore.State;
        _chat.SetMessages(state.Messages, forceScroll: false);
        _chat.SetThinking(_thinking);
        _status.Update(
            state,
            _tabs.LabelOf(_tabs.ActiveId ?? string.Empty) ?? string.Empty);
        _input.UpdateHint(state.Session.Agent, state.Session.Model, state.Status);
        _approval.Update(state.PendingToolRequest);
        if (_root is not null)
        {
            TerminalGuiLayout.SetApprovalVisible(
                _root, _input, _status, _approval, state.PendingToolRequest is not null);
        }
    }
}
