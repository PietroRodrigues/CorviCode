// Orquestração da TUI (RF-07): compõe o host in-process (mesma composição do
// REPL), fio as views portadas na Onda 3, executa turnos via TurnService e
// recebe eventos do Core via TuiEventSink (Dispatcher para a thread de UI).
// Origem: pontos de entrada das frentes (CliApplication) + TerminalGuiApplication
// da implementação de referência (git show 356cd89), enxugada para o escopo RF-07
// (turno completo, cancelamento, aprovação, thinking, métricas, cópia/cola,
// /sair, /clear, /help, aba draft). Menu "/", pickers, modelos e restauração de
// sessões chegam nas RFs 11/12/13/15.
// Guardrails: literais de UI em Constants (§10.2); views nunca chamam o Core
// diretamente — apenas este orquestrador via TurnService (§10.3).
using Contracts.Protocol;
using CorviCode.App;
using CorviCode.Tui.Services;
using CorviCode.Tui.State;
using CorviCode.Tui.Views;
using Core.Abstractions;
using Core.Engine;
using Harness.Configuration;
using Harness.DependencyInjection;
using Infrastructure.Llm;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Terminal.Gui.App;
using Terminal.Gui.Drivers;
using Terminal.Gui.Input;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;
using Cst = Contracts.Constants.Constants;

namespace CorviCode.Tui.App;

public sealed class TuiApplication(
    TurnService turns,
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

    // Overlay do menu "/" — portado para o layout; a fiação é RF-13.
    private readonly CommandMenuView _menuOverlay = new();

    private readonly EnvironmentLabelProvider _environment = new();

    private SessionTabsState _tabs = SessionTabsState.Empty;
    private IApplication? _app;
    private Window _root = null!;
    private Timer? _thinkingTimer;
    private string _thinking = string.Empty;
    private int _thinkingFrame;
    private long _lastCtrlCMs;
    private bool _uiRunning;
    private string _environmentLabel = string.Empty;

    /// <summary>
    /// Composition root da frente TUI: mesmo host in-process do REPL (D2 —
    /// TurnService compartilhado), com o TuiEventSink como sink único.
    /// </summary>
    public static int Run()
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            ContentRootPath = AppContext.BaseDirectory
        });

        var configuration = HostConfigurationLoader.Load(builder.Configuration);

        // Log apenas em arquivo: a TUI é dona do console.
        configuration.ConfigureLogging(builder.Logging);

        // A TUI é a única sink de eventos do processo.
        var sink = new TuiEventSink();
        builder.Services.AddSingleton(sink);
        builder.Services.AddSingleton<IEventSink>(sink);

        builder.Services
            .AddPiHostCore(configuration)
            .AddOllamaIntegration(configuration)
            .AddAgentTools(configuration);

        // Registry de sessões e adaptador in-process compartilhado (D2).
        builder.Services.AddSingleton<SessionOrchestratorRegistry>();
        builder.Services.AddSingleton<TurnService>();

        using var host = builder.Build();
        var turns = host.Services.GetRequiredService<TurnService>();

        var bootstrapper = host.Services.GetRequiredService<OllamaBootstrapper>();
        AppDomain.CurrentDomain.ProcessExit += (_, _) => bootstrapper.StopOnExit();

        // O Ollama sobe em segundo plano; a TUI não espera pelo bootstrap.
        // Quando o provedor responde, o num_ctx real ajusta o orçamento.
        _ = Task.Run(async () =>
        {
            try
            {
                await bootstrapper.StartAsync(CancellationToken.None);
                var detected = await host.Services.GetRequiredService<ILlmProvider>()
                    .GetContextWindowAsync(CancellationToken.None);
                if (detected is { } contextWindow)
                {
                    host.Services.GetRequiredService<ContextBudgetManager>()
                        .SetModelContextLimit(
                            Math.Min(contextWindow, configuration.Ollama.NumCtx));
                }
            }
            catch
            {
                // Bootstrap é best-effort: a TUI segue com o limite configurado.
            }
        });

        var application = new TuiApplication(turns, sink, configuration);
        return application.RunAsync(CancellationToken.None).GetAwaiter().GetResult();
    }

    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        Theme.EnsureRegistered();
        _app = Application.Create();
        if (_app is null)
        {
            return ExitCodes.Failure;
        }

        // Init materializa o driver: sem ele, RunAsync lança NotInitializedException.
        _app.Init();

        BuildViews();
        WireEvents();
        RenderAll();

        // Rótulo de ambiente uma única vez no boot (o provider pode spawnar git;
        // nunca repetir por StateChanged).
        _environmentLabel = _environment.Build(configuration.Workspace);
        RenderSession();

        sink.Dispatcher = action => InvokeFromBackground(action);
        sink.ByCorrelation = correlationId =>
            _correlations.TryGetValue(correlationId, out var store) ? store : null;
        sink.BySession = sessionId =>
            _stores.TryGetValue(sessionId, out var store) ? store : null;

        // Aba draft inicial + inicialização da sessão antes do loop: com a UI
        // ainda sem driver em execução, os eventos são aplicados direto no
        // estado (status "conectando…" → snapshot → "pronto").
        NewDraftTab();
        await InitializeActiveTabAsync();

        ConsoleCancelEventHandler onCancel = (_, eventArgs) =>
        {
            // Ctrl+C nunca encerra a TUI: no máximo interrompe o turno ativo.
            // Em terminais raw o atalho chega como tecla (HandleKey); este
            // handler é a rede de segurança para terminais cooked.
            eventArgs.Cancel = true;
            try
            {
                CancelActiveTurns();
                _ = turns.CancelAsync(null, CancellationToken.None);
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
        // hierarquia de navegação: garante o foco no prompt quando a sessão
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

            CancelActiveTurns();
            _ = turns.CancelAsync(null, CancellationToken.None);

            _app.Dispose();
            _app = null;
        }

        return ExitCodes.Success;
    }

    private static bool OnError(Exception exception)
    {
        Console.Error.WriteLine(exception);
        return true;
    }

    private void OnSessionBegun(object? sender, SessionTokenEventArgs _) =>
        _input.FocusField();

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
        _tabBar.NewTabClicked += (_, _) => NewDraftTab();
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
        // BT-14: com aprovação pendente, y/Y/n/N/Esc têm prioridade absoluta.
        if (ActiveStore.State.PendingToolRequest is not null)
        {
            var grapheme = key.AsGrapheme;
            var decision = ApprovalDecision.Evaluate(
                hasPending: true,
                yKey: grapheme is "y" or "Y",
                nOrEscKey: grapheme is "n" or "N" || key == Key.Esc);

            if (decision != ApprovalKeyResult.None)
            {
                DecideCurrent(decision == ApprovalKeyResult.Approve);
                return true;
            }
        }

        // Ctrl+C nunca encerra a TUI: copia seleção, cancela turno ou avisa.
        if (Matches(key, Key.C.WithCtrl))
        {
            HandleCtrlC();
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

        if (!CtrlOf(key) && !AltOf(key) && key == Key.Esc)
        {
            // Sem aprovação pendente (tratada acima): cancela o turno ativo.
            if (ActiveStore.State.Busy)
            {
                CancelCurrentTurn();
            }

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

        // O foco nunca sai do prompt nesta TUI.
        if (key == Key.Tab)
        {
            return true;
        }

        return false;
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

    /// <summary>Comandos digitados diretamente no prompt (/sair, /exit, /clear, /help).</summary>
    private bool TryRunSlashCommand(string raw)
    {
        var text = raw.Trim();

        if (text.Equals(Cst.Cli.SlashSair, StringComparison.OrdinalIgnoreCase) ||
            text.Equals(Cst.Cli.SlashExit, StringComparison.OrdinalIgnoreCase))
        {
            _app?.RequestStop();
            return true;
        }

        if (text.Equals(Cst.Cli.SlashClear, StringComparison.OrdinalIgnoreCase))
        {
            _ = ClearContextAsync();
            return true;
        }

        if (text.Equals(Cst.Cli.SlashHelp, StringComparison.OrdinalIgnoreCase))
        {
            DispatchToStore(ActiveStore, new SystemAction(Cst.TuiText.SlashHelpText));
            return true;
        }

        if (text.StartsWith(Cst.TuiText.Slash, StringComparison.Ordinal))
        {
            DispatchToStore(ActiveStore, new SystemAction(string.Format(
                Cst.Cli.UnknownSlashTemplate, text)));
            return true;
        }

        return false;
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

    private void HandleCtrlC()
    {
        var now = Environment.TickCount64;
        if (now - _lastCtrlCMs < Cst.TuiLimits.CtrlCDebounceMilliseconds)
        {
            return;
        }

        _lastCtrlCMs = now;
        var store = ActiveStore;

        // Leitura espelha o handleCtrlC do legado: seleção do chat (screen) e
        // seleção do prompt (input).
        var screenText = _chat.SelectedText;
        var inputText = _input.SelectedText;

        switch (CtrlCDecision.Evaluate(screenText, inputText, store.Busy))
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

    private void CancelActiveTurns()
    {
        foreach (var cts in _turns.Values)
        {
            cts.Cancel();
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

    private async Task InitializeActiveTabAsync()
    {
        if (_tabs.ActiveId is not { } sessionId)
        {
            return;
        }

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

    /// <summary>Ctrl+V: cola o clipboard do prompt (substituindo a seleção).</summary>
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

    // ------------------------------------------------------------------- abas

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

    private void ActivateTabAt(int index)
    {
        if (index < 0 || index >= _tabs.Tabs.Count)
        {
            return;
        }

        _tabs = SessionTabs.Activate(_tabs, _tabs.Tabs[index]);
        RenderTabs();
        RenderSession();
    }

    private void CloseTabAt(int index)
    {
        if (index < 0 || index >= _tabs.Tabs.Count)
        {
            return;
        }

        var sessionId = _tabs.Tabs[index];
        var isDraft = _tabs.IsDraft(sessionId);
        RemoveTab(sessionId);

        if (!isDraft)
        {
            // Sessão real: some do host; a falha não trava a UI (aba já saiu).
            _ = Task.Run(async () =>
            {
                try
                {
                    await turns.DeleteSessionAsync(sessionId, CancellationToken.None);
                }
                catch
                {
                    // Melhor esforço: o host pode já não ter a sessão.
                }
            });
        }

        if (_tabs.Tabs.Count == 0)
        {
            NewDraftTab();
            return;
        }

        RenderTabs();
        RenderSession();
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
            _tabs.LabelOf(_tabs.ActiveId ?? string.Empty) ?? string.Empty,
            _environmentLabel);
        _input.UpdateHint(state.Session.Agent, state.Session.Model, state.Status);
        _approval.Update(state.PendingToolRequest);
        if (_root is not null)
        {
            TerminalGuiLayout.SetApprovalVisible(
                _root, _input, _status, _approval,
                state.PendingToolRequest is not null);
        }
    }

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

    private static class ExitCodes
    {
        public const int Success = 0;
        public const int Failure = 1;
    }
}