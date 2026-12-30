// Orquestração da TUI (RF-07 + Onda 4): compõe o host in-process (mesma
// composição do REPL), fio as views portadas na Onda 3, executa turnos via
// TurnService e recebe eventos do Core via TuiEventSink (Dispatcher para a
// thread de UI). Origem: pontos de entrada das frentes (CliApplication) +
// TerminalGuiApplication da implementação de referência (git show 356cd89).
// Escopo completo (RF-07 + RF-11..RF-15): turno/streaming/cancelamento/
// aprovação/thinking/métricas, cópia/cola, abas (Ctrl+T/W/PgUp/PgDn, Alt+1..9),
// menu "/" com filtro e infos, pickers (sessões Ctrl+O, modelos /model),
// doctor real (RF-14), rename (BT-05c), notices com timer de 1800 ms (RF-15)
// e restauração da sessão mais recente no boot.
// Guardrails: literais de UI em Constants (§10.2); views nunca chamam o Core
// diretamente - apenas este orquestrador via TurnService (§10.3).
using System.Collections.Concurrent;
using System.Diagnostics;
using Contracts.Models;
using Contracts.Protocol;
using CorviCode.App;
using CorviCode.Tui.Services;
using CorviCode.Tui.State;
using CorviCode.Tui.Views;
using Core.Abstractions;
using Core.Engine;
using CorviCode.Configuration;
using CorviCode.DependencyInjection;
using Infrastructure.Diagnostics;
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
    // Correção 2 (FIX_TUI_Cont §4): as coleções são acessadas da thread de UI,
    // dos fluxos StartDetached (thread pool) e das threads de publicação do
    // Core (sink.ByCorrelation/BySession). _correlations só faz adição/
    // consulta/remoção simples → ConcurrentDictionary. _stores e _turns têm
    // operações compostas (criar+assinar evento; cancelar+descartar CTS) →
    // lock curto dedicado a cada uma, nunca segurado durante um await.
    private readonly Dictionary<string, SessionStore> _stores = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, SessionStore> _correlations = new(StringComparer.Ordinal);
    private readonly Dictionary<string, CancellationTokenSource> _turns = new(StringComparer.Ordinal);
    private readonly object _storesGate = new();
    private readonly object _turnsGate = new();
    private readonly TabBarView _tabBar = new();
    private readonly ChatView _chat = new();
    private readonly InputView _input = new();
    private readonly StatusBarView _status = new();
    private readonly ApprovalView _approval = new();

    // Painel do menu "/" e dos seletores (sessões/info) — desde o
    // FIX_TUI_MENU §4 participa do fluxo vertical real (chat cede e recupera
    // espaço), e não é mais overlay sobre o chat; a fiação é RF-13.
    private readonly CommandMenuView _menuOverlay = new();

    // Notificação temporária não modal no canto superior direito
    // (FIX_TUI_MENU §8): administrada pelo App (timer único reiniciável,
    // referência ShowNotice); complementar às notificações da StatusBar.
    // FIX_TUI_MENU_CONT P2: geração exclusiva por notificação — o callback
    // de expiração só oculta o toast se sua geração ainda for a corrente.
    private readonly ToastView _toast = new();
    private readonly NotificationGate _toastGate = new();

    private readonly EnvironmentLabelProvider _environment = new();

    private SessionTabsState _tabs = SessionTabsState.Empty;
    private CommandMenuState _menu = CommandMenuState.Closed;
    private PickerState _picker = PickerState.Closed;
    private IReadOnlyList<ModelListEntry> _lastModels = [];
    private IReadOnlyList<SessionMetadata> _lastSessions = [];
    private IApplication? _app;
    private Window _root = null!;
    private Timer? _thinkingTimer;
    private Timer? _noticeTimer;
    private Timer? _toastTimer;
    private string _thinking = string.Empty;
    private int _thinkingFrame;
    private long _lastCtrlCMs;
    private bool _syncingInput;
    private bool _uiRunning;

    // Correção 4 (FIX_TUI_Cont §6): marcado como PRIMEIRO sinal do
    // encerramento. A partir daqui nenhum callback — dispatcher, timer ou
    // evento atrasado do Core — pode mais tocar nas views.
    private volatile bool _shutdownStarted;
    private string _environmentLabel = string.Empty;

    // Notice temporário da StatusBar (RF-09/RF-15): texto efêmero ("Copiado!",
    // "Turno cancelado", "Modelo ativo: X") que expira após NoticeMilliseconds.
    // Diferente de state.Status (ciclo de vida: "conectando…", "pronto"), que
    // aparece no hint do input e só é substituído por outro StatusAction.
    private string _notice = string.Empty;

    // Métricas de render do turno atual (diagnóstico FIX_TUI: tempo gasto na
    // apresentação separado do tempo de geração). Zeradas a cada submit;
    // escritas apenas na thread de UI.
    private int _renderCount;
    private long _renderMs;

    // Sessão aguardando o novo título (BT-05c): o próximo texto enviado vira
    // o título; texto iniciando com "/" cancela o rename e segue o fluxo.
    private string? _awaitingRename;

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
        var sink = new TuiEventSink
        {
            // Diagnóstico (FIX_TUI Etapa 5): descartes e marcos de streaming
            // ficam rastreados no log do host (best-effort, nunca lança).
            Trace = message => DiagnosticsPaths.Append(
                configuration.LogPath, $"[tui] {message}")
        };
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
        // Correção 2 (FIX_TUI_Cont §4.2): o sink resolve stores a partir das
        // threads de publicação do Core — _correlations é ConcurrentDictionary
        // e _stores é lido sob o mesmo lock dos demais acessos compostos.
        sink.ByCorrelation = correlationId =>
            _correlations.TryGetValue(correlationId, out var store) ? store : null;
        sink.BySession = sessionId =>
        {
            lock (_storesGate)
            {
                return _stores.TryGetValue(sessionId, out var store) ? store : null;
            }
        };

        // Boot (RF-11): restaura a sessão mais recente ou cria um draft; com a
        // UI ainda sem driver em execução, os eventos são aplicados direto no
        // estado (status "conectando…" → snapshot → "pronto").
        await LoadInitialSessionAsync();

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

        // Redimensionamento do terminal (FIX_TUI_MENU §4): o menu dinâmico
        // tem altura fixada por âncora — ao mudar a geometria, o painel
        // aberto é re-renderizado (MenuRowsForHeight recalcula as linhas,
        // preservando o piso do chat e o cromo do menu).
        if (_app.Driver is { } driver)
        {
            driver.SizeChanged += OnDriverSizeChanged;
        }

        try
        {
            _uiRunning = true;
            await _app.RunAsync(_root, cancellationToken, OnError);
        }
        finally
        {
            // Correção 4 (FIX_TUI_Cont §6): encerramento previsível. O sinal
            // vem primeiro: a partir daqui InvokeFromBackground descarta tudo.
            _shutdownStarted = true;
            _uiRunning = false;

            // O sink não tem mais para onde rotear: dispatcher e resolvidores
            // desligados — eventos do Core que chegarem após o início do
            // encerramento são descartados no próprio sink (store null).
            sink.Dispatcher = null;
            sink.ByCorrelation = null;
            sink.BySession = null;

            _thinkingTimer.Dispose();
            _thinkingTimer = null;
            _noticeTimer?.Dispose();
            _noticeTimer = null;

            // Toast (§8): o encerramento cancela e descarta o timer; o
            // guard _shutdownStarted impede callbacks atrasados de tocar a
            // view depois do dispose do driver.
            _toastTimer?.Dispose();
            _toastTimer = null;

            _app.SessionBegun -= OnSessionBegun;
            Console.CancelKeyPress -= onCancel;

            if (_app.Driver is { } disposedDriver)
            {
                disposedDriver.SizeChanged -= OnDriverSizeChanged;
            }

            // Cancelamento dos turnos ativos (snapshot sob lock — seguro
            // mesmo com fluxos finalizando em paralelo). Os CTS NÃO são
            // descartados aqui: o dono do descarte é FinishTurn (finally de
            // RunTurnAsync), que só roda depois de o orquestrador concluir —
            // descartar no shutdown violaria "não descarte recursos enquanto
            // existe operação que pode utilizá-los" (CTS.Dispose é idempotente
            // e TryCancel trata a corrida ObjectDisposedException).
            CancelActiveTurns();
            _ = turns.CancelAsync(null, CancellationToken.None);

            _app.Dispose();
            _app = null;
        }

        return ExitCodes.Success;
    }

    private bool OnError(Exception exception)
    {
        // O console é dono da TUI: stack trace não vai para Console.Error
        // (corromperia a tela). O erro fica visível no chat e no log do host.
        TraceLog("ui-fault: " + exception);

        try
        {
            DispatchToStore(ActiveStore, new SystemAction(string.Format(
                Cst.TuiText.InternalErrorTemplate, exception.Message)));
        }
        catch
        {
            // Falha ao reportar falha não pode propagar para o loop.
        }

        return true;
    }

    /// <summary>
    /// Rastreio best-effort no log do host (diagnóstico de travamentos
    /// silenciosos: início/fim de turnos, inicializações e boot). Nunca lança.
    /// </summary>
    private void TraceLog(string message) =>
        DiagnosticsPaths.Append(configuration.LogPath, $"[tui] {message}");

    /// <summary>
    /// Inicia trabalho assíncrono fire-and-forget FORA da thread de UI.
    /// A thread pool não possui SynchronizationContext: as continuações não
    /// são postadas na fila do loop do Terminal.Gui (_postedCallbacks), que
    /// não é drenada enquanto ocioso — causa raiz do turno congelar em
    /// "pensando…" (FIX_TUI: dump do processo mostrou a continuação do
    /// ReadAllAsync presa nessa fila). A UI continua sendo atualizada apenas
    /// via InvokeFromBackground (Application.Invoke, drenado normalmente).
    /// </summary>
    private void StartDetached(Func<Task> work) =>
        _ = Task.Run(async () =>
        {
            try
            {
                await work();
            }
            catch (Exception exception)
            {
                // Rede de segurança: os fluxos tratam os próprios erros; aqui
                // só se evita exceção não observada silenciosa.
                TraceLog($"detached-fault err={exception.GetType().Name}: {exception.Message}");
            }
        });

    private void OnSessionBegun(object? sender, SessionTokenEventArgs _) =>
        _input.FocusField();

    /// <summary>
    /// Redimensionamento do terminal (FIX_TUI_MENU §4): reancora o painel
    /// aberto com a geometria nova — a altura dinâmica do menu é recalculada
    /// (MenuRowsForHeight) preservando o piso do chat e o cromo. O evento
    /// chega na thread do monitor do driver: o re-render só acontece na UI
    /// (após o encerramento o guard descarta — nenhum callback toca views
    /// depois do dispose).
    /// </summary>
    private void OnDriverSizeChanged(object? sender, EventArgs e)
    {
        InvokeFromBackground(() =>
        {
            _root.SetNeedsLayout();
            _app?.LayoutAndDraw(true);

            if (_menu.Open)
            {
                RenderMenu();
            }
            else if (_picker.Open)
            {
                RenderPicker();
            }
        });
    }

    private void BuildViews()
    {
        _root = new Window
        {
            BorderStyle = null,
            ShadowStyle = null
        };

        TerminalGuiLayout.Apply(
            _root, _tabBar, _chat, _input, _status, _approval,
            _menuOverlay, _toast);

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
        // Correção 4 (FIX_TUI_Cont §6): após o início do encerramento a ação
        // é descartada — eventos atrasados do Core e callbacks pendentes não
        // podem atualizar views depois do dispose do driver.
        if (_shutdownStarted)
        {
            return;
        }

        // O streaming chega de thread pool: todo toque em view volta para a UI.
        // Antes do loop (ou sem app) a ação roda direto: não há driver disputando.
        if (!_uiRunning || _app is null)
        {
            action();
            return;
        }

        // A verificação também roda NA execução: um Invoke enfileirado antes
        // do loop parar pode ser drenado durante o dispose.
        _app.Invoke(() =>
        {
            if (!_shutdownStarted)
            {
                action();
            }
        });
    }

    private void DispatchToStore(SessionStore store, SessionAction action) =>
        InvokeFromBackground(() => store.Dispatch(action));

    /// <summary>
    /// Notice efêmero da StatusBar (RF-09/RF-15): exibe <paramref name="text"/>
    /// e agenda a limpeza após <c>NoticeMilliseconds</c> (1800 ms, contrato
    /// §11.2 item 9). Notices sucessivos reiniciam o timer.
    /// </summary>
    private void ShowNotice(string text)
    {
        InvokeFromBackground(() =>
        {
            _notice = text;
            _noticeTimer?.Dispose();
            _noticeTimer = new Timer(
                _ => InvokeFromBackground(() =>
                {
                    _notice = string.Empty;
                    _noticeTimer?.Dispose();
                    _noticeTimer = null;
                    RenderSession();
                }),
                null,
                Cst.TuiLimits.NoticeMilliseconds,
                System.Threading.Timeout.Infinite);
            RenderSession();
        });
    }

    // ---------------------------------------------------------------- teclado

    private bool HandleKey(Key key)
    {
        // BT-14: com aprovação pendente, y/Y/n/N/Esc têm prioridade absoluta.
        if (ActiveStore.State.PendingToolRequest is not null)
        {
            var approvalGrapheme = key.AsGrapheme;
            var decision = ApprovalDecision.Evaluate(
                hasPending: true,
                yKey: approvalGrapheme is "y" or "Y",
                nOrEscKey: approvalGrapheme is "n" or "N" || key == Key.Esc);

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

        if (Matches(key, Key.P.WithCtrl))
        {
            _input.FocusField();
            return true;
        }

        // Picker e menu consomem as teclas enquanto abertos.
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
            StartDetached(() => OpenSessionPickerAsync());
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
            StartDetached(() => ClearContextAsync());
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

        if (!CtrlOf(key) && !AltOf(key) && key == Key.Esc)
        {
            // Sem aprovação pendente (tratada acima): cancela o turno ativo.
            if (ActiveStore.State.Busy)
            {
                CancelCurrentTurn();
            }

            return true;
        }

        // "/" em campo vazio abre o menu de comandos (RF-13).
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
        // BT-05c: com rename pendente, o próximo texto é o novo título;
        // texto "/" cancela o rename e segue o fluxo normal de comandos.
        if (_awaitingRename is { } awaiting)
        {
            _awaitingRename = null;
            if (!text.StartsWith(Cst.TuiText.Slash, StringComparison.Ordinal) &&
                !string.IsNullOrWhiteSpace(text))
            {
                StartDetached(() => RenameActiveSessionAsync(awaiting, text.Trim()));
                return;
            }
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
        lock (_turnsGate)
        {
            _turns[correlationId] = cts;
        }
        _renderCount = 0;
        _renderMs = 0;
        TraceLog($"turn-submit cid={correlationId} session={sessionId} chars={text.Length}");
        store.Dispatch(new SubmitAction(
            correlationId, text, DateTimeOffset.UtcNow.UtcTicks));
        _input.Clear();
        StartDetached(() => RunTurnAsync(sessionId, store, correlationId, text, cts));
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
            StartDetached(() => ClearContextAsync());
            return true;
        }

        if (text.Equals(Cst.Cli.SlashHelp, StringComparison.OrdinalIgnoreCase))
        {
            DispatchToStore(ActiveStore, new SystemAction(Cst.TuiText.SlashHelpText));
            return true;
        }

        if (text.Equals(Cst.TuiText.ModelCommand, StringComparison.OrdinalIgnoreCase))
        {
            // FIX_TUI_MENU §6: /model abre o MESMO menu integrado — a
            // listagem real vive dentro do CommandMenuView, não em um
            // seletor independente.
            OpenModelListMenu();
            return true;
        }

        if (text.StartsWith(Cst.TuiText.ModelCommand + " ", StringComparison.OrdinalIgnoreCase))
        {
            CloseMenu();
            HandleModelCommandArgument(
                text[(Cst.TuiText.ModelCommand.Length + 1)..].Trim());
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

    /// <summary>Argumento de <c>/model &lt;alvo&gt;</c>: índice 1-based na última lista ou nome (RF-12).</summary>
    private void HandleModelCommandArgument(string argument)
    {
        if (argument.Length == 0)
        {
            // FIX_TUI_MENU §6: /model sem argumento abre a lista integrada.
            OpenModelListMenu();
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

            // FIX_TUI_MENU_CONT P2: sessão de origem capturada na UI antes
            // do segundo plano (mesmo padrão do menu integrado).
            ScheduleModelSwitch(_lastModels[index - 1].Name);
            return;
        }

        var target = _lastModels.FirstOrDefault(model =>
            string.Equals(model.Name, argument, StringComparison.OrdinalIgnoreCase));
        if (target is null)
        {
            DispatchToStore(ActiveStore, new SystemAction(Cst.TuiText.ModelNotFound));
            return;
        }

        // FIX_TUI_MENU_CONT P2: sessão de origem capturada na UI antes do
        // segundo plano (mesmo padrão do menu integrado).
        ScheduleModelSwitch(target.Name);
    }

    private async Task RunTurnAsync(
        string sessionId,
        SessionStore store,
        string correlationId,
        string text,
        CancellationTokenSource cts)
    {
        TraceLog($"turn-start cid={correlationId} session={sessionId}");
        try
        {
            await turns.RunTurnAsync(sessionId, text, correlationId, cts.Token);
            TraceLog($"turn-end cid={correlationId} renders={_renderCount} renderMs={_renderMs}");
        }
        catch (OperationCanceledException)
        {
            TraceLog($"turn-cancelled cid={correlationId} renders={_renderCount} renderMs={_renderMs}");
            // Rede de segurança: se o cancelamento aconteceu na fila do gate o
            // orquestrador não publica final; o marcador ainda precisa fechar
            // a bolha (Finish ignora final duplicado).
            DispatchToStore(store, new StreamFinalAction(
                correlationId, DateTimeOffset.UtcNow.UtcTicks));
        }
        catch (Exception exception)
        {
            TraceLog($"turn-fault cid={correlationId} renders={_renderCount} renderMs={_renderMs} " +
                     $"err={exception.GetType().Name}: {exception.Message}");
            DispatchToStore(store, new ErrorAction(
                correlationId, ErrorCodes.Internal, exception.Message));
            DispatchToStore(store, new StreamFinalAction(
                correlationId, DateTimeOffset.UtcNow.UtcTicks));
        }
        finally
        {
            _correlations.TryRemove(correlationId, out _);
            FinishTurn(correlationId, cts);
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
                if (TryCopyToClipboard(text))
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

                    ShowNotice(Cst.TuiText.CopiedSelection);
                }

                return;

            case CtrlCAction.Cancel:
                CancelCurrentTurn(notice: true);
                return;

            default:
                ShowNotice(Cst.TuiText.NoTurnRunning);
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

        CancelTurn(correlationId);

        store.Dispatch(new CancelAction(correlationId));
        if (notice)
        {
            ShowNotice(Cst.TuiText.TurnCancelled);
        }
    }

    /// <summary>
    /// Cancela o turno de uma correlação específica. A consulta ao registro é
    /// feita sob lock; o Cancel roda fora do lock (callbacks de token podem
    /// reentrar). ObjectDisposedException coberto em <see cref="TryCancel"/>:
    /// a finalização do turno pode ter vencido a corrida de cancelamento.
    /// </summary>
    private void CancelTurn(string correlationId)
    {
        CancellationTokenSource? cts;
        lock (_turnsGate)
        {
            _turns.TryGetValue(correlationId, out cts);
        }

        if (cts is not null)
        {
            TryCancel(cts);
        }
    }

    /// <summary>
    /// Cancela todos os turnos ativos (Ctrl+C em terminal cooked, encerramento).
    /// O snapshot é tirado sob lock: a enumeração nunca corre em paralelo com
    /// as remoções de <see cref="RunTurnAsync"/> nem com registros de novos
    /// turnos — cenários que lançariam InvalidOperationException no
    /// Dictionary original.
    /// </summary>
    private void CancelActiveTurns()
    {
        CancellationTokenSource[] snapshot;
        lock (_turnsGate)
        {
            snapshot = [.. _turns.Values];
        }

        foreach (var cts in snapshot)
        {
            TryCancel(cts);
        }
    }

    /// <summary>
    /// Encerra o ciclo de vida de um turno concluído: remove o registro sob
    /// lock, cancela (rede de segurança contra a corrida cancelamento ×
    /// finalização — um Cancel concorrente ainda pode segurar a referência) e
    /// descarta o CTS uma única vez, nunca sob lock.
    /// </summary>
    private void FinishTurn(string correlationId, CancellationTokenSource cts)
    {
        lock (_turnsGate)
        {
            _turns.Remove(correlationId, out _);
        }

        TryCancel(cts);
        cts.Dispose();
    }

    private static void TryCancel(CancellationTokenSource cts)
    {
        try
        {
            cts.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // O turno já foi finalizado e descartado por FinishTurn: não há
            // mais nada a cancelar (caso esperado de ciclo de vida, não falha).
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
        // Correção 1 (FIX_TUI_Cont §3): ClearContextAsync roda via
        // StartDetached — o dispatch do store volta pela thread de UI.
        DispatchToStore(store, new ClearAction());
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
            _correlations.TryRemove(correlationId, out _);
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

        // Sessão já carregada (snapshot aplicado): reativar a aba não reinsere
        // "carregando sessão…" nem rele o transcript — o estado persiste no
        // store e o status reflete a realidade (FIX_TUI).
        if (store.State.Initialized)
        {
            TraceLog($"init-skip session={sessionId}");
            return;
        }

        var correlationId = Guid.NewGuid().ToString("D");
        _correlations[correlationId] = store;
        TraceLog($"init-start session={sessionId}");
        DispatchToStore(store, new StatusAction(Cst.TuiStatus.LoadingSession));
        try
        {
            await turns.InitializeAsync(sessionId, correlationId, CancellationToken.None);
            TraceLog($"init-end session={sessionId}");
        }
        catch (Exception exception)
        {
            TraceLog($"init-fault session={sessionId} err={exception.GetType().Name}: {exception.Message}");
            DispatchToStore(store, new ErrorAction(
                correlationId, ErrorCodes.SessionFailure,
                $"{Cst.TuiText.SessionLoadFailed} ({exception.Message})"));
        }
        finally
        {
            _correlations.TryRemove(correlationId, out _);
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
    /// Fallback seguro: sem driver/clipboard suportado -> notice ClipboardUnavailable;
    /// falha na escrita -> notice CopyFailed. Nunca lança.
    /// </summary>
    private bool TryCopyToClipboard(string text)
    {
        var clipboard = _app?.Clipboard;
        if (clipboard is null || !clipboard.IsSupported)
        {
            ShowNotice(Cst.TuiText.ClipboardUnavailable);
            return false;
        }

        if (!clipboard.TrySetClipboardData(text))
        {
            ShowNotice(Cst.TuiText.CopyFailed);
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
            ShowNotice(Cst.TuiText.ClipboardUnavailable);
            return;
        }

        if (!clipboard.TryGetClipboardData(out var text) || string.IsNullOrEmpty(text))
        {
            ShowNotice(Cst.TuiText.PasteFailed);
            return;
        }

        _input.Paste(text);
    }

    // ----------------------------------------------------------------- menu

    private void OnInputValueChanged(object? sender, string value)
    {
        if (_syncingInput || !_menu.Open || _picker.Open)
        {
            return;
        }

        // FIX_TUI_MENU §5: o menu vive do "/" no campo — apagá-lo (ou
        // substituir o texto por algo sem o prefixo, como num select-all +
        // delete) fecha o menu imediatamente e devolve o espaço ao chat.
        if (!value.StartsWith(Cst.TuiText.Slash, StringComparison.Ordinal))
        {
            CloseMenu();
            return;
        }

        // O texto após "/" é a pesquisa; o índice reinicia a cada mudança
        // (reducer MenuQueryAction), e o Backspace atualiza na hora via
        // ValueChanged.
        var query = value[Cst.TuiText.Slash.Length..];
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
        // FIX_TUI_MENU_CONT P1: o fechamento passa pelo reducer — a geração
        // de requisições é preservada (RequestId nunca é reutilizado ao
        // fechar/reabrir o menu) e o estado fechado tem fonte única.
        _menu = CommandMenu.Reduce(_menu, new MenuCloseAction());
        AnchorPanel(visible: false, itemRows: 0);
        _input.Clear();
        _input.FocusField();
    }

    /// <summary>
    /// Ancoragem do painel compartilhado (menu "/" e seletores) no fluxo
    /// vertical: abrir reduz o chat, fechar devolve o espaço
    /// (FIX_TUI_MENU §4). O orçamento de linhas é calculado pelo layout
    /// (<see cref="TerminalGuiLayout.MenuRowsForHeight"/>), que preserva o
    /// piso do chat e o cromo do menu em telas pequenas.
    /// </summary>
    private void AnchorPanel(bool visible, int itemRows) =>
        TerminalGuiLayout.AnchorMenu(_root, _approval, _menuOverlay, visible, itemRows);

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

        // FIX_TUI_MENU §6: "Selecionar modelo" não sai mais do menu — a
        // solicitação de listagem é consumida uma única vez aqui e o I/O
        // roda em StartDetached (nunca bloqueia a UI); o menu permanece
        // aberto exibindo o carregamento.
        if (_menu.Models.ListingRequested)
        {
            if (!CommandMenu.SamePath(before, _menu))
            {
                // Entrou na lista: o campo volta a "/" (filtro recomeça).
                SetInputSlash();
            }

            StartModelListing();
            return;
        }

        // Modelo confirmado dentro da lista: troca consumida uma única vez,
        // menu fechado (fluxo de seleção) e a operação existente de troca
        // reutilizada — a sessão de origem é capturada na UI antes do
        // segundo plano (FIX_TUI_MENU_CONT P2).
        if (_menu.Models.PendingSwitch is { } model)
        {
            _menu = CommandMenu.Reduce(_menu, new MenuModelSwitchConsumedAction());
            CloseMenu();
            ScheduleModelSwitch(model);
            return;
        }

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
            // FIX_TUI_MENU_CONT P1: comando direto reconhecido no contexto
            // atual é EXECUTADO (painel fechado antes — "fechar corretamente
            // quando necessário"; /model reabre no modo lista integrada);
            // qualquer outro texto é pesquisa normal e Enter confirma o item
            // destacado. A classificação explícita (DirectCommandDecision)
            // evita os dois extremos já ocorridos: TryRunSlashCommand para
            // todo texto "/" (MenuEnter inalcançável, pesquisa virava
            // "comando desconhecido") e Enter que nunca executa comandos
            // (/sair, /model...). Um ou outro — o mesmo Enter nunca executa
            // um comando e confirma um item simultaneamente.
            var submitted = _input.Value;
            if (DirectCommandDecision.Evaluate(submitted, _menu) ==
                DirectCommandResult.RunDirectCommand)
            {
                CloseMenu();
                TryRunSlashCommand(submitted);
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
                StartDetached(() => OpenSessionPickerAsync());
                break;
            case MenuActionKind.ClearContext:
                StartDetached(() => ClearContextAsync());
                break;
            case MenuActionKind.Quit:
                _app?.RequestStop();
                break;
            case MenuActionKind.SetDefaultModel:
                // TODO(FIX_TUI_MENU §7): persistência de "modelo padrão" não
                // existe no Core — não apresentar a ação como concluída até
                // existir integração real.
                ShowComingSoon();
                break;
            case MenuActionKind.RenameSession:
                // BT-05c: só sessão persistida tem metadado para renomear;
                // draft sem materialização fica de fora (sem erro ruidoso).
                if (_tabs.ActiveId is { } renameId && !_tabs.IsDraft(renameId))
                {
                    _awaitingRename = renameId;
                    DispatchToStore(
                        ActiveStore,
                        new SystemAction(Cst.TuiText.RenamePromptNotice));
                }

                break;
        }

        if (pending.PendingSelection != MenuSelectionSource.None)
        {
            OpenSelectionPicker(pending.PendingSelection);
        }
        else if (pending.PendingInfo.Length > 0)
        {
            // Doctor real (RF-14/BT-15): os segmentos do grupo /system/doctor
            // coletam dados vivos; os demais são textos estáticos de Constants.
            switch (pending.PendingInfo)
            {
                case "backend":
                    StartDetached(() => ShowDoctorBackendAsync());
                    break;
                case "logs":
                    ShowDoctorLogs();
                    break;
                default:
                    ShowInfo(ResolveInfo(pending.PendingInfo));
                    break;
            }
        }
    }

    /// <summary>
    /// Doctor backend (RF-14/BT-15): pinga o catálogo (/api/tags via
    /// TurnService) e reporta modelo ativo, versão do assembly e workspace.
    /// </summary>
    private async Task ShowDoctorBackendAsync()
    {
        var version = typeof(TuiApplication).Assembly.GetName().Version?.ToString()
            ?? string.Empty;
        string detail;
        try
        {
            var result = await turns.ListModelsAsync(
                _tabs.ActiveId, CancellationToken.None);
            detail = result.Ok
                ? string.Format(
                    Cst.TuiText.DoctorBackendOnlineTemplate,
                    turns.ActiveModel(_tabs.ActiveId ?? string.Empty),
                    version,
                    configuration.Workspace)
                : string.Format(
                    Cst.TuiText.DoctorBackendOfflineTemplate,
                    result.Error ?? string.Empty,
                    version,
                    configuration.Workspace);
        }
        catch (Exception exception)
        {
            // Ollama fora do ar: o doctor reporta em vez de falhar calado.
            detail = string.Format(
                Cst.TuiText.DoctorBackendOfflineTemplate,
                exception.Message,
                version,
                configuration.Workspace);
        }

        // Correção 1 (FIX_TUI_Cont §3): ShowInfo toca input/overlay — o
        // doctor roda via StartDetached, o painel só abre na thread de UI.
        InvokeFromBackground(() => ShowInfo(detail));
    }

    /// <summary>Doctor logs (RF-14/BT-15): caminho + cauda real do log do host.</summary>
    private void ShowDoctorLogs()
    {
        var lines = new List<string>
        {
            string.Format(Cst.TuiText.LogsInfoTemplate, configuration.LogPath)
        };

        try
        {
            var tail = HostLogReader.ReadTail(
                configuration.LogPath,
                Cst.TuiLimits.DoctorLogTailLines,
                Cst.TuiLimits.DoctorLogTailBytes);
            if (tail.Count == 0)
            {
                lines.Add(Cst.TuiText.DoctorLogsEmpty);
            }
            else
            {
                lines.AddRange(tail);
            }
        }
        catch (Exception exception)
        {
            lines.Add(string.Format(
                Cst.TuiText.DoctorLogsReadFailedTemplate, exception.Message));
        }

        ShowInfo(string.Join('\n', lines));
    }

    /// <summary>
    /// Painéis de informação do menu (RF-13). Textos vivem em Constants.Tui
    /// (§10.2); os segmentos do doctor ("backend"/"logs") são tratados à parte
    /// em ConsumeMenuPending porque coletam dados vivos (RF-14).
    /// </summary>
    private string ResolveInfo(string segment) => segment switch
    {
        "params" => string.Format(
            Cst.TuiText.ModelParamInfoTemplate,
            configuration.Ollama.NumCtx,
            turns.DefaultModel),
        "default" => string.Format(
            Cst.TuiText.DefaultModelInfoTemplate, turns.DefaultModel),
        "status" => string.Format(
            Cst.TuiText.ProviderStatusTemplate, configuration.Ollama.BaseUrl),
        // TODO(FIX_TUI_MENU §7): download de modelos não é operação do
        // produto (não iniciar operações inexistentes) — "Em breve" em vez
        // de simular.
        "pull" => string.Join(
            Cst.TuiText.NewLine,
            Cst.TuiText.ComingSoonTitle,
            Cst.TuiText.ComingSoonMessage),
        "endpoint" => string.Format(
            Cst.TuiText.EndpointInfoTemplate, configuration.Ollama.BaseUrl),
        "prompt" => Cst.TuiText.AgentPromptInfo,
        "permissions" => Cst.TuiText.ToolSafetyInfo,
        "steps" => string.Format(
            Cst.TuiText.AgentStepsTemplate, Cst.Limits.MaxToolIterations),
        "context" => string.Format(
            Cst.TuiText.ContextInfoTemplate,
            ActiveStore.State.Context.Used,
            ActiveStore.State.Context.Limit,
            ActiveStore.State.Context.Percent),
        "help" => Cst.TuiText.KeymapInfo,
        _ => Cst.TuiText.MenuNoMatches
    };

    private void OpenSelectionPicker(MenuSelectionSource source)
    {
        switch (source)
        {
            case MenuSelectionSource.LocalModels:
                // FIX_TUI_MENU §6 (defensivo): a seleção de modelos vive
                // dentro do menu — uma pendência residual abre a lista
                // integrada, nunca um seletor independente.
                OpenModelListMenu();
                break;

            // TODO(FIX_TUI_MENU §7): Provedores e Agentes não têm integração
            // real — não há troca de provider/agente exposta pelo Core. Até
            // existir, apresentam "Em breve": nunca simulam conexão, nunca
            // alteram o provedor/agente ativo ficticiamente. O status real
            // permanece consultável (/modelos/providers/status) e o agente
            // ativo é informação de configuração (/agents/rules/*).
            case MenuSelectionSource.Providers:
            case MenuSelectionSource.Agents:
                ShowComingSoon();
                break;
        }
    }

    /// <summary>
    /// "Em breve" (FIX_TUI_MENU §7): identificação clara de funcionalidade
    /// ainda sem integração real — sem simular a operação inexistente.
    /// Apresentação via toast não modal (FIX_TUI_MENU §8).
    /// </summary>
    private void ShowComingSoon() =>
        ShowToast(Cst.TuiText.ComingSoonTitle, Cst.TuiText.ComingSoonMessage);

    /// <summary>
    /// Notificação temporária não modal no canto superior direito
    /// (FIX_TUI_MENU §8): mesmo gerenciamento do ShowNotice — timer único
    /// reiniciado a cada nova notificação, descartado no encerramento e
    /// protegido contra callbacks atrasados (InvokeFromBackground descarta
    /// após o início do shutdown). As notificações da StatusBar são
    /// preservadas (mecanismos complementares).
    /// </summary>
    private void ShowToast(string title, string message)
    {
        InvokeFromBackground(() =>
        {
            // FIX_TUI_MENU_CONT P2: geração exclusiva por notificação. O
            // callback antigo (timer de notificação substituída) pode ainda
            // estar pendente — sem a geração, ele ocultaria o toast novo
            // antes da hora.
            var generation = _toastGate.Open();
            TerminalGuiLayout.ShowToast(_root, _toast, title, message);

            _toastTimer?.Dispose();
            _toastTimer = new Timer(
                _ => InvokeFromBackground(() =>
                {
                    // Callback capturou a própria geração: se uma notificação
                    // mais nova a substituiu, não oculta nada (e nem toca no
                    // timer corrente — que pertence à nova notificação).
                    if (!_toastGate.IsCurrent(generation))
                    {
                        return;
                    }

                    TerminalGuiLayout.HideToast(_toast);
                    _toastTimer?.Dispose();
                    _toastTimer = null;
                }),
                null,
                Cst.TuiLimits.NoticeMilliseconds,
                System.Threading.Timeout.Infinite);
        });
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
        // FIX_TUI_MENU §6: no modo lista de modelos os itens são os modelos
        // reais da geração corrente; fora dele, a árvore de comandos.
        var items = _menu.Models.InModelList
            ? BuildModelItems()
            : ResolveMenuItems();

        var index = Math.Min(_menu.Index, Math.Max(items.Count - 1, 0));
        var rows = TerminalGuiLayout.MenuRowsForHeight(
            _root, _input, _approval, items.Count);
        AnchorPanel(_menu.Open, rows);
        _menuOverlay.Render(
            Cst.TuiText.MenuTitle,
            CommandMenu.PathLabel(_menu),
            items,
            index,
            Cst.TuiText.MenuFooter,
            _menu.Query,
            rows);
    }

    private List<CommandMenuItem> ResolveMenuItems()
    {
        var items = new List<CommandMenuItem>();
        foreach (var node in CommandMenu.ResolveChildren(_menu))
        {
            items.Add(new CommandMenuItem(
                node.Segment, node.Command, node.Label, MenuRightFor(node)));
        }

        // FIX_TUI_MENU_CONT P2 (defeito conexo descoberto na auditoria): um
        // filtro sem resultados chegava à view com itemCount=0 → orçamento 0
        // → altura do menu = cromo, mas a view desenhava mensagem + rodapé
        // além dessa altura (rodapé cortado). O item-mensagem é sintetizado
        // aqui — mesmo padrão de BuildModelItems — para que o layout reserve
        // a linha e o rodapé permaneça íntegro.
        if (items.Count == 0)
        {
            items.Add(ModelMessage(Cst.TuiText.MenuNoMatches));
        }

        return items;
    }

    /// <summary>
    /// Itens da lista de modelos dentro do menu (FIX_TUI_MENU §6):
    /// carregamento, erro legível, lista vazia, filtro sem correspondência
    /// ou os modelos reais — nome à esquerda, tamanho/quantização/ativo no
    /// detalhe à direita (FormatModelDetail).
    /// </summary>
    private List<CommandMenuItem> BuildModelItems()
    {
        var models = _menu.Models;

        if (models.Phase == MenuModelsPhase.Loading)
        {
            return [ModelMessage(Cst.TuiText.ModelsLoading)];
        }

        if (models.Phase == MenuModelsPhase.Failed)
        {
            return [ModelMessage(models.Error)];
        }

        var query = _menu.Query;
        var filtered = string.IsNullOrEmpty(query)
            ? models.Items
            : [.. models.Items.Where(model =>
                model.Name.Contains(query, StringComparison.OrdinalIgnoreCase))];

        if (filtered.Count == 0)
        {
            var message = models.Items.Count == 0
                ? Cst.TuiText.ModelsEmpty
                : Cst.TuiText.MenuNoMatches;
            return [ModelMessage(message)];
        }

        return [.. filtered.Select(model => new CommandMenuItem(
            model.Name,
            model.Name,
            model.Name,
            FormatModelDetail(model)))];
    }

    private static CommandMenuItem ModelMessage(string text) =>
        new(string.Empty, string.Empty, text, string.Empty);

    private string MenuRightFor(CommandNode node) =>
        node.Kind == MenuNodeKind.Selection && node.Source == MenuSelectionSource.LocalModels
            ? CurrentModelLabel()
            : node.Command;

    private string CurrentModelLabel()
    {
        var model = ActiveStore.State.Session.Model;
        return model == Cst.TuiText.Ellipsis ? string.Empty : model;
    }

    // ---------------------------------------------------------------- picker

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

    private async Task OpenSessionPickerAsync()
    {
        IReadOnlyList<PickerItem> items;
        try
        {
            var sessions = await turns.ListSessionsAsync(CancellationToken.None);
            // Metadados em cache: o seed de modelo/agente ao abrir a aba não
            // precisa de nova leitura de disco (evita "…" no hint).
            _lastSessions = sessions;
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

    /// <summary>
    /// FIX_TUI_MENU §6: abre o menu integrado já no modo lista de modelos
    /// ("/model" e "/model" sem argumento). A listagem real vem do
    /// TurnService (modelos do Ollama, com o ativo identificado) — nenhum
    /// seletor independente nem catálogo estático.
    /// </summary>
    private void OpenModelListMenu()
    {
        _menu = CommandMenu.Reduce(_menu, new MenuOpenAction());
        _menu = CommandMenu.Reduce(_menu, new MenuModelsRequestAction());
        SetInputSlash();
        StartModelListing();
    }

    /// <summary>
    /// Consome a solicitação de listagem exatamente uma vez e consulta o
    /// backend sem bloquear a interface (contrato StartDetached). A
    /// resposta só é aplicada com proteção contra resultados atrasados.
    /// </summary>
    private void StartModelListing()
    {
        _menu = CommandMenu.Reduce(_menu, new MenuModelsRequestConsumedAction());
        RenderMenu();

        var requestId = _menu.Models.RequestId;
        var sessionId = _tabs.ActiveId;
        StartDetached(async () =>
        {
            try
            {
                var result = await turns.ListModelsAsync(sessionId, CancellationToken.None);
                if (result.Ok)
                {
                    ApplyModelsOutcome(
                        new MenuModelsLoadedAction(result.Models, requestId),
                        requestId,
                        sessionId);
                }
                else
                {
                    ApplyModelsOutcome(
                        new MenuModelsFailedAction(
                            result.Error ?? Cst.TuiText.ModelPickerUnavailable,
                            requestId),
                        requestId,
                        sessionId);
                }
            }
            catch (Exception exception)
            {
                // Backend indisponível: mensagem legível no menu, sem
                // encerrar ou congelar a TUI.
                ApplyModelsOutcome(
                    new MenuModelsFailedAction(exception.Message, requestId),
                    requestId,
                    sessionId);
            }
        });
    }

    /// <summary>
    /// Aplica o resultado da listagem somente enquanto a resposta for
    /// válida (FIX_TUI_MENU §6): a aplicação rodando (InvokeFromBackground
    /// descarta após o encerramento), a solicitação ainda é a geração
    /// corrente, o menu continua no mesmo contexto e a sessão de origem
    /// segue ativa. O reducer repete a guarda de geração (dupla proteção).
    /// </summary>
    private void ApplyModelsOutcome(
        CommandMenuAction outcome,
        int requestId,
        string? sessionId)
    {
        InvokeFromBackground(() =>
        {
            if (!_menu.Open ||
                !_menu.Models.InModelList ||
                _menu.Models.RequestId != requestId ||
                _tabs.ActiveId != sessionId)
            {
                return;
            }

            _menu = CommandMenu.Reduce(_menu, outcome);
            if (outcome is MenuModelsLoadedAction loaded)
            {
                // Listagem válida em cache para /model <nome|número>.
                _lastModels = loaded.Models;
            }

            RenderMenu();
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

        // FIX_TUI_MENU §6: o picker independente continua sendo o seletor de
        // SESSÕES (Ctrl+O); a troca de modelos acontece dentro do menu.
        if (kind == PickerKind.Sessions)
        {
            OpenSessionTab(item.Id, item.Label);
        }
    }

    private void ClosePicker()
    {
        _picker = PickerState.Closed;
        AnchorPanel(visible: false, itemRows: 0);
        _input.FocusField();
    }

    private void RenderPicker()
    {
        var items = _picker.VisibleItems;
        var index = Math.Min(_picker.Index, Math.Max(items.Count - 1, 0));
        var footer = Cst.TuiText.PickerFooter;
        var rows = TerminalGuiLayout.MenuRowsForHeight(
            _root, _input, _approval, items.Count);
        AnchorPanel(_picker.Open, rows);
        _menuOverlay.Render(
            _picker.Title,
            string.Empty,
            [.. items.Select(item =>
                new CommandMenuItem(item.Id, string.Empty, item.Label, item.Right))],
            index,
            footer,
            _picker.Query,
            rows);
    }

    // ---------------------------------------------------------------- modelos

    /// <summary>
    /// Agenda a troca de modelo para a sessão DE ORIGEM (FIX_TUI_MENU_CONT
    /// P2): sessionId e store são capturados na thread da UI, ANTES do
    /// StartDetached — uma mudança posterior de aba nunca redireciona a
    /// operação. Pontos de chamada: seleção pelo menu integrado e os
    /// comandos diretos /model &lt;nome|número&gt;.
    /// </summary>
    private void ScheduleModelSwitch(string model)
    {
        if (_tabs.ActiveId is not { } sessionId)
        {
            return;
        }

        var store = ActiveStore;
        StartDetached(() => SwitchModelAsync(sessionId, model, store));
    }

    /// <summary>
    /// Troca o modelo da sessão de origem: identificadores recebidos
    /// explicitamente (capturados na thread da UI por
    /// <see cref="ScheduleModelSwitch"/>). Este método roda fora da UI e
    /// NÃO consulta _tabs.ActiveId — erros e confirmação pertencem à store
    /// de origem, mesmo que a aba ativa tenha mudado durante a execução.
    /// </summary>
    private async Task SwitchModelAsync(
        string sessionId,
        string model,
        SessionStore store)
    {
        var correlationId = Guid.NewGuid().ToString("D");
        _correlations[correlationId] = store;
        try
        {
            await turns.SwitchModelAsync(sessionId, model, correlationId, CancellationToken.None);
            ShowNotice(string.Format(
                Cst.TuiText.ModelActiveNoticeTemplate,
                model));
        }
        catch (Exception exception)
        {
            DispatchToStore(store, new ErrorAction(
                correlationId, ErrorCodes.Internal, exception.Message));
        }
        finally
        {
            _correlations.TryRemove(correlationId, out _);
        }
    }

    private void CopySessionId()
    {
        if (_tabs.ActiveId is not { } sessionId)
        {
            return;
        }

        if (TryCopyToClipboard(sessionId))
        {
            ShowNotice(string.Format(
                Cst.TuiText.CopiedTemplate, SessionTabs.ShortSessionId(sessionId)));
        }
    }

    // ------------------------------------------------------------- renomear

    /// <summary>BT-05c: aplica o novo título ao metadado persistido e à aba.</summary>
    private async Task RenameActiveSessionAsync(string sessionId, string title)
    {
        // Mesmo teto dos títulos gerados automaticamente (SessionMetadata).
        var truncated = title.Length > Cst.Limits.SessionTitleCharacters
            ? title[..Cst.Limits.SessionTitleCharacters]
            : title;
        try
        {
            await turns.RenameSessionAsync(sessionId, truncated, CancellationToken.None);
            // Correção 1 (FIX_TUI_Cont §3): executado via StartDetached — a
            // aba e o TabBar só são tocados de volta na thread de UI.
            InvokeFromBackground(() =>
            {
                _tabs = SessionTabs.OpenSession(_tabs, sessionId, truncated);
                RenderTabs();
            });
            ShowNotice(string.Format(
                Cst.TuiText.SessionRenamedTemplate, truncated));
        }
        catch (Exception exception)
        {
            DispatchToStore(ActiveStore, new ErrorAction(
                string.Empty, ErrorCodes.SessionFailure, exception.Message));
        }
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

    private void CloseTabById(string sessionId)
    {
        if (!_tabs.IsDraft(sessionId))
        {
            // Paridade com a TUI TS: fechar aba de sessão salva a remove do host.
            StartDetached(() => DeleteSessionAsync(sessionId));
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

    private void CycleTab(int delta)
    {
        if (_tabs.Tabs.Count <= 1)
        {
            return;
        }

        _tabs = SessionTabs.Cycle(_tabs, delta);
        RenderTabs();
        RenderSession();
    }

    private void OpenSessionTab(string sessionId, string label)
    {
        _tabs = SessionTabs.OpenSession(_tabs, sessionId, label);
        var store = StoreFor(sessionId);
        var metadata = _lastSessions.FirstOrDefault(session => session.Id == sessionId);
        if (metadata is not null)
        {
            SeedSessionInfo(store, sessionId, metadata.Model, metadata.Agent);
        }

        RenderTabs();
        RenderSession();
        StartDetached(() => InitializeSessionAsync(sessionId));
        _input.FocusField();
    }

    /// <summary>
    /// Boot (RF-11): todas as sessões salvas viram abas (da mais antiga para a
    /// mais nova); como <see cref="SessionTabs.OpenSession"/> ativa a última
    /// aberta, a sessão mais recente fica em foco. Modelo/agente são semeados
    /// dos metadados (o hint não mostra "…" antes do primeiro snapshot).
    /// Sem sessões (ou em falha), cria um draft inicializado ("conectando…" →
    /// "pronto"). As demais abas inicializam sob demanda ao serem ativadas
    /// (<see cref="ActivateTabAt"/>).
    /// </summary>
    private async Task LoadInitialSessionAsync()
    {
        try
        {
            var sessions = (await turns.ListSessionsAsync(CancellationToken.None))
                .OrderBy(session => session.UpdatedAt, StringComparer.Ordinal)
                .ToList();

            if (sessions.Count > 0)
            {
                foreach (var session in sessions)
                {
                    var label = string.IsNullOrWhiteSpace(session.Title)
                        ? SessionTabs.ShortSessionId(session.Id)
                        : session.Title;
                    _tabs = SessionTabs.OpenSession(_tabs, session.Id, label);
                    SeedSessionInfo(
                        StoreFor(session.Id), session.Id, session.Model, session.Agent);
                }

                _lastSessions = sessions;
                var latest = sessions[^1];
                TraceLog($"boot-restore-all tabs={sessions.Count} active={latest.Id}");
                RenderTabs();
                RenderSession();
                await InitializeSessionAsync(latest.Id);
                return;
            }
        }
        catch (Exception exception)
        {
            TraceLog($"boot-fallback-draft err={exception.GetType().Name}: {exception.Message}");
            var sessionId = Guid.NewGuid().ToString("D");
            _tabs = SessionTabs.CreateDraft(_tabs, sessionId, Cst.TuiText.NewSessionLabel);
            var store = StoreFor(sessionId);
            SeedSessionInfo(store, sessionId, turns.DefaultModel, configuration.Agent.AgentName);
            RenderTabs();
            RenderSession();
            DispatchToStore(store, new ErrorAction(
                string.Empty, ErrorCodes.SessionFailure, exception.Message));
            return;
        }

        TraceLog("boot-draft");
        NewDraftTab();
        await InitializeActiveTabAsync();
    }

    private void NewDraftTab()
    {
        var sessionId = Guid.NewGuid().ToString("D");
        _tabs = SessionTabs.CreateDraft(_tabs, sessionId, Cst.TuiText.NewSessionLabel);
        var store = StoreFor(sessionId);
        // Draft nasce com o modelo/agente padrão configurado: o hint mostra a
        // informação real desde a abertura, sem esperar o primeiro snapshot.
        SeedSessionInfo(store, sessionId, turns.DefaultModel, configuration.Agent.AgentName);
        RenderTabs();
        RenderSession();
        _input.Clear();
        _input.FocusField();
    }

    /// <summary>
    /// Semear informação REAL da sessão (modelo/agente) antes do primeiro
    /// snapshot: um store novo começa com "…" no hint do prompt, o que dava a
    /// impressão de desconexão. Stores que já têm informação real (snapshot
    /// aplicado ou troca de modelo em runtime) não são tocados.
    /// </summary>
    private void SeedSessionInfo(SessionStore store, string sessionId, string model, string agent)
    {
        if (store.State.Session.Model != Cst.TuiText.Ellipsis)
        {
            return;
        }

        DispatchToStore(store, new SessionInfoAction(sessionId, model, agent));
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
        StartDetached(() => InitializeActiveTabAsync());
        _input.FocusField();
    }

    private void CloseTabAt(int index)
    {
        if (index < 0 || index >= _tabs.Tabs.Count)
        {
            return;
        }

        CloseTabById(_tabs.TabAt(index));
    }

    private void RemoveTab(string sessionId)
    {
        _tabs = SessionTabs.Close(_tabs, sessionId);

        // Correção 2 (FIX_TUI_Cont §4.1): a remoção do registro respeita o
        // mesmo lock das leituras do sink. Turnos ainda em execução sobre o
        // store removido continuam corretos: RunTurnAsync e _correlations
        // guardam a referência da instância (eventos não migram para um novo
        // store da mesma sessão reaberta).
        lock (_storesGate)
        {
            _stores.Remove(sessionId, out _);
        }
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
        // Correção 2 (FIX_TUI_Cont §4.1): criação + assinatura do StateChanged
        // é operação composta; o lock garante que uma sessão nunca receba dois
        // stores distintos (o turno sempre fala com a mesma instância).
        lock (_storesGate)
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
        var sw = Stopwatch.StartNew();
        try
        {
            RenderSessionCore();
        }
        finally
        {
            _renderCount++;
            _renderMs += sw.ElapsedMilliseconds;
        }
    }

    private void RenderSessionCore()
    {
        var state = ActiveStore.State;
        _chat.SetMessages(state.Messages, forceScroll: false);
        _chat.SetThinking(_thinking);
        _status.Update(
            state,
            _tabs.LabelOf(_tabs.ActiveId ?? string.Empty) ?? string.Empty,
            _environmentLabel,
            _notice);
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
