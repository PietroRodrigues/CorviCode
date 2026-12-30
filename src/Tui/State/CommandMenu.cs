// Menu "/" puro: árvore de comandos estilo menu de jogo + máquina de estados.
// Origem: src/Tui/src/constants/commandTree.ts + src/Tui/src/ui/commandMenuState.ts
// (port de git show a6574da:src/Tui.TerminalGui/State/CommandMenu.cs, RF-03).
// BT-01/BT-04/BT-05d aplicados na árvore: removidos /modelos/providers/connect
// (ApiKeyModal era ficção), /agents/subagents (demo fake), /system/theme/*
// (appearances fake; dark fixo é decisão) e /session/compact|fork (sem API no Core).
// Finalidade: navegação local testável; ações reais ficam pendentes no estado
// e são consumidas pelo App (convenção "pending" da TUI OpenTUI).
// FIX_TUI_MENU §6: a seleção de modelos vive dentro do próprio menu —
// estado puro de listagem (fase, itens reais do Ollama, erro, geração da
// solicitação e troca pendente), consumido pelo App via TurnService.
using Contracts.Protocol;
using Cst = Contracts.Constants.Constants;

namespace CorviCode.Tui.State;

public enum MenuNodeKind
{
    Group,
    Selection,
    Info,
    Action
}

public enum MenuActionKind
{
    None,
    NewSession,
    OpenSession,
    ClearContext,
    Quit,
    SetDefaultModel,

    /// <summary>Renomear a sessão ativa (BT-05c): o próximo texto digitado vira o título.</summary>
    RenameSession
}

public enum MenuSelectionSource
{
    None,
    LocalModels,
    Providers,
    Agents
}

public sealed record CommandNode(
    string Segment,
    string Label,
    string Command,
    MenuNodeKind Kind,
    MenuActionKind Action = MenuActionKind.None,
    MenuSelectionSource Source = MenuSelectionSource.None,
    IReadOnlyList<CommandNode>? Children = null);

/// <summary>Árvore estática do menu; rótulos vivem em Constants.TuiMenu.</summary>
public static class CommandTree
{
    public static IReadOnlyList<CommandNode> Root { get; } =
    [
        Group(
            "modelos",
            Cst.TuiMenu.ModelsRoot,
            "/modelos",
            [
                Group(
                    "model",
                    Cst.TuiMenu.ModelActive,
                    "/modelos/model",
                    [
                        Node("select", Cst.TuiMenu.ModelSelect, "/modelos/model/select",
                            MenuNodeKind.Selection, Source: MenuSelectionSource.LocalModels),
                        Node("params", Cst.TuiMenu.ModelParams, "/modelos/model/params",
                            MenuNodeKind.Info),
                        Node("default", Cst.TuiMenu.ModelDefault, "/modelos/model/default",
                            MenuNodeKind.Action, Action: MenuActionKind.SetDefaultModel)
                    ]),
                Group(
                    "providers",
                    Cst.TuiMenu.Providers,
                    "/modelos/providers",
                    [
                        Node("list", Cst.TuiMenu.ProvidersList, "/modelos/providers/list",
                            MenuNodeKind.Selection, Source: MenuSelectionSource.Providers),
                        Node("status", Cst.TuiMenu.ProvidersStatus, "/modelos/providers/status",
                            MenuNodeKind.Info)
                    ]),
                Group(
                    "local-models",
                    Cst.TuiMenu.LocalModels,
                    "/modelos/local-models",
                    [
                        Node("list", Cst.TuiMenu.LocalModelsList, "/modelos/local-models/list",
                            MenuNodeKind.Selection, Source: MenuSelectionSource.LocalModels),
                        Node("pull", Cst.TuiMenu.LocalModelsPull, "/modelos/local-models/pull",
                            MenuNodeKind.Info),
                        Node("endpoint", Cst.TuiMenu.LocalModelsEndpoint,
                            "/modelos/local-models/endpoint", MenuNodeKind.Info)
                    ])
            ]),
        Group(
            "agents",
            Cst.TuiMenu.AgentsRoot,
            "/agents",
            [
                Node("switch", Cst.TuiMenu.AgentsSwitch, "/agents/switch",
                    MenuNodeKind.Selection, Source: MenuSelectionSource.Agents),
                Group(
                    "rules",
                    Cst.TuiMenu.AgentsRules,
                    "/agents/rules",
                    [
                        Node("prompt", Cst.TuiMenu.AgentsPrompt, "/agents/rules/prompt",
                            MenuNodeKind.Info),
                        Node("permissions", Cst.TuiMenu.AgentsPermissions, "/agents/rules/permissions",
                            MenuNodeKind.Info),
                        Node("steps", Cst.TuiMenu.AgentsSteps, "/agents/rules/steps",
                            MenuNodeKind.Info)
                    ])
            ]),
        Group(
            "session",
            Cst.TuiMenu.SessionRoot,
            "/session",
            [
                Node("new", Cst.TuiMenu.SessionNew, "/session/new",
                    MenuNodeKind.Action, Action: MenuActionKind.NewSession),
                Node("resume", Cst.TuiMenu.SessionResume, "/session/resume",
                    MenuNodeKind.Action, Action: MenuActionKind.OpenSession),
                Node("rename", Cst.TuiMenu.SessionRename, "/session/rename",
                    MenuNodeKind.Action, Action: MenuActionKind.RenameSession),
                Node("clear", Cst.TuiMenu.SessionClear, "/session/clear",
                    MenuNodeKind.Action, Action: MenuActionKind.ClearContext),
                Node("context", Cst.TuiMenu.SessionContext, "/session/context",
                    MenuNodeKind.Info)
            ]),
        Group(
            Cst.TuiMenu.SystemSegment,
            Cst.TuiMenu.SystemRoot,
            "/system",
            [
                Group(
                    "keys",
                    Cst.TuiMenu.Keys,
                    "/system/keys",
                    [
                        Node("help", Cst.TuiMenu.KeysHelp, "/system/keys/help",
                            MenuNodeKind.Info)
                    ]),
                Group(
                    "doctor",
                    Cst.TuiMenu.Doctor,
                    "/system/doctor",
                    [
                        Node("backend", Cst.TuiMenu.DoctorBackend, "/system/doctor/backend",
                            MenuNodeKind.Info),
                        Node("logs", Cst.TuiMenu.DoctorLogs, "/system/doctor/logs",
                            MenuNodeKind.Info)
                    ])
            ]),
        Group(
            "exit",
            Cst.TuiMenu.ExitRoot,
            "/exit",
            [
                Node("quit", Cst.TuiMenu.ExitQuit, "/exit/quit",
                    MenuNodeKind.Action, Action: MenuActionKind.Quit)
            ])
    ];

    private static CommandNode Group(
        string segment,
        string label,
        string command,
        IReadOnlyList<CommandNode> children) =>
        new(segment, label, command, MenuNodeKind.Group, Children: children);

    private static CommandNode Node(
        string segment,
        string label,
        string command,
        MenuNodeKind kind,
        MenuActionKind Action = MenuActionKind.None,
        MenuSelectionSource Source = MenuSelectionSource.None) =>
        new(segment, label, command, kind, Action, Source);
}

public abstract record CommandMenuAction;

public sealed record MenuOpenAction : CommandMenuAction;

public sealed record MenuQueryAction(string Query) : CommandMenuAction;

public sealed record MenuMoveAction(int Delta) : CommandMenuAction;

public sealed record MenuEnterAction : CommandMenuAction;

public sealed record MenuEscapeAction : CommandMenuAction;

public sealed record MenuCloseAction : CommandMenuAction;

// FIX_TUI_MENU §6 — ações tipadas da seleção de modelos no menu. O App
// consome ListingRequested/PendingSwitch exatamente uma vez (ações de
// consumo) e aplica o resultado do backend com a geração atual (Loaded/
// Failed são rejeitados pelo reducer quando obsoletos).

/// <summary>Solicita a listagem real de modelos (nova geração).</summary>
public sealed record MenuModelsRequestAction : CommandMenuAction;

/// <summary>Conclui a listagem com os modelos do backend.</summary>
public sealed record MenuModelsLoadedAction(
    IReadOnlyList<ModelListEntry> Models,
    int RequestId) : CommandMenuAction;

/// <summary>Falha a listagem (backend indisponível); mensagem legível.</summary>
public sealed record MenuModelsFailedAction(string Error, int RequestId)
    : CommandMenuAction;

/// <summary>Consome a solicitação pendente de listagem (App inicia o I/O).</summary>
public sealed record MenuModelsRequestConsumedAction : CommandMenuAction;

/// <summary>Registra o modelo selecionado (troca pendente).</summary>
public sealed record MenuModelSelectedAction(string ModelName) : CommandMenuAction;

/// <summary>Consome a solicitação pendente de troca (App executa uma vez).</summary>
public sealed record MenuModelSwitchConsumedAction : CommandMenuAction;

/// <summary>Fase da listagem de modelos dentro do menu (FIX_TUI_MENU §6).</summary>
public enum MenuModelsPhase
{
    /// <summary>Fora da lista de modelos (navegação normal da árvore).</summary>
    None,

    /// <summary>Listagem solicitada; Aguardando a resposta do backend.</summary>
    Loading,

    /// <summary>Listagem concluída; itens navegáveis/selecionáveis.</summary>
    Loaded,

    /// <summary>Backend indisponível ou falha; mensagem legível em Error.</summary>
    Failed
}

/// <summary>
/// Estado puro da seleção de modelos no menu (FIX_TUI_MENU §6): lista real,
/// carregamento, erro, identificação da solicitação (geração monotônica —
/// respostas atrasadas de gerações anteriores são descartadas pelo reducer)
/// e o modelo aguardando troca, consumido uma única vez pelo App.
/// </summary>
public sealed record MenuModelsState(
    /// <summary>Solicitação de listagem pendente de consumo pelo App.</summary>
    bool ListingRequested,
    MenuModelsPhase Phase,
    IReadOnlyList<ModelListEntry> Items,
    string Error,
    /// <summary>Geração da solicitação atual (identifica respostas válidas).</summary>
    int RequestId,
    /// <summary>Modelo selecionado aguardando execução da troca.</summary>
    string? PendingSwitch)
{
    public static MenuModelsState None { get; } = new(
        false,
        MenuModelsPhase.None,
        [],
        string.Empty,
        0,
        null);

    /// <summary>O menu está no modo lista de modelos?</summary>
    public bool InModelList => Phase != MenuModelsPhase.None;

    /// <summary>
    /// Abre uma nova geração de listagem: invalida qualquer resposta em
    /// voo (RequestId antigo) e limpa itens/erro/troca pendente.
    /// </summary>
    public MenuModelsState RequestListing() => new(
        true,
        MenuModelsPhase.Loading,
        [],
        string.Empty,
        RequestId + 1,
        null);

    /// <summary>
    /// Sai do modo lista (Esc) e é o transportador da geração nos resetes do
    /// menu (fechar/reabrir — FIX_TUI_MENU_CONT P1). O RequestId é preservado:
    /// a resposta atrasada da geração encerrada continua sendo descartada.
    /// </summary>
    public MenuModelsState LeaveList() => this with
    {
        ListingRequested = false,
        Phase = MenuModelsPhase.None,
        Items = [],
        Error = string.Empty,
        PendingSwitch = null
    };
}

public sealed record CommandMenuState(
    bool Open,
    IReadOnlyList<string> Path,
    string Query,
    int Index,
    MenuActionKind PendingAction,
    MenuSelectionSource PendingSelection,
    string PendingInfo,
    // FIX_TUI_MENU §6: seleção de modelos dentro do menu. Parâmetro
    // obrigatório (sem default null!): o compilador cobra toda construção
    // a passar o estado de modelos correto.
    MenuModelsState Models)
{
    public static CommandMenuState Closed { get; } = new(
        false,
        [],
        string.Empty,
        0,
        MenuActionKind.None,
        MenuSelectionSource.None,
        string.Empty,
        MenuModelsState.None);
}

public static class CommandMenu
{
    public static CommandMenuState Reduce(CommandMenuState state, CommandMenuAction action) =>
        action switch
        {
            // FIX_TUI_MENU_CONT P1: os resetes carregam a geração de
            // requisições — RequestId nunca é reutilizado durante a vida da
            // aplicação (respostas antigas seguem descartáveis mesmo depois
            // de fechar/reabrir o menu).
            MenuOpenAction => CloseKeepingGeneration(state) with { Open = true },
            MenuQueryAction query => Query(state, query),
            MenuMoveAction move => Move(state, move.Delta),
            MenuEnterAction => Enter(state),
            MenuEscapeAction => Escape(state),
            MenuCloseAction => CloseKeepingGeneration(state),

            // FIX_TUI_MENU §6 — seleção de modelos dentro do menu.
            MenuModelsRequestAction => state with
            {
                Open = true,
                Models = state.Models.RequestListing()
            },
            MenuModelsLoadedAction loaded => ModelsLoaded(state, loaded),
            MenuModelsFailedAction failed => ModelsFailed(state, failed),
            MenuModelsRequestConsumedAction => state.Models.ListingRequested
                ? state with { Models = state.Models with { ListingRequested = false } }
                : state,
            MenuModelSelectedAction selected =>
                state.Models.InModelList && state.Models.Phase == MenuModelsPhase.Loaded
                    ? state with { Models = state.Models with { PendingSwitch = selected.ModelName } }
                    : state,
            MenuModelSwitchConsumedAction => state.Models.PendingSwitch is null
                ? state
                : state with { Models = state.Models with { PendingSwitch = null } },

            _ => state
        };

    /// <summary>
    /// Conclui a listagem somente para a geração corrente: uma resposta
    /// atrasada (RequestId antigo, fora do Loading ou já fora do modo lista)
    /// é descartada — FIX_TUI_MENU §6 "proteção contra resultados atrasados".
    /// </summary>
    private static CommandMenuState ModelsLoaded(
        CommandMenuState state,
        MenuModelsLoadedAction action)
    {
        if (!IsCurrentGeneration(state, action.RequestId) ||
            state.Models.Phase != MenuModelsPhase.Loading)
        {
            return state;
        }

        return state with
        {
            Models = state.Models with
            {
                Phase = MenuModelsPhase.Loaded,
                Items = action.Models,
                Error = string.Empty
            }
        };
    }

    private static CommandMenuState ModelsFailed(
        CommandMenuState state,
        MenuModelsFailedAction action)
    {
        if (!IsCurrentGeneration(state, action.RequestId) ||
            state.Models.Phase != MenuModelsPhase.Loading)
        {
            return state;
        }

        return state with
        {
            Models = state.Models with
            {
                Phase = MenuModelsPhase.Failed,
                Items = [],
                Error = action.Error
            }
        };
    }

    private static bool IsCurrentGeneration(CommandMenuState state, int requestId) =>
        state.Models.InModelList && state.Models.RequestId == requestId;

    /// <summary>
    /// Filhos do nível atual após o filtro. No modo lista de modelos
    /// (FIX_TUI_MENU §6) os "filhos" são os modelos reais da geração
    /// corrente — navegação/Enter do menu são reutilizados sem um segundo
    /// sistema de seleção.
    /// </summary>
    public static IReadOnlyList<CommandNode> ResolveChildren(CommandMenuState state)
    {
        if (state.Models.InModelList)
        {
            return ModelNodes(state);
        }

        var nodes = CommandTree.Root;
        foreach (var segment in state.Path)
        {
            var match = nodes.FirstOrDefault(node => node.Segment == segment);
            nodes = match?.Children ?? [];
        }

        return Filter(nodes, state.Query);
    }

    /// <summary>
    /// Nós sintetizados a partir da listagem Loaded (filtrados pela
    /// pesquisa). Fora do Loaded (Loading/Failed) não há nós navegáveis:
    /// a view apresenta a mensagem de fase.
    /// </summary>
    private static IReadOnlyList<CommandNode> ModelNodes(CommandMenuState state)
    {
        if (state.Models.Phase != MenuModelsPhase.Loaded)
        {
            return [];
        }

        var query = state.Query;
        var items = string.IsNullOrEmpty(query)
            ? state.Models.Items
            : [.. state.Models.Items.Where(model =>
                model.Name.Contains(query, StringComparison.OrdinalIgnoreCase))];

        return [.. items.Select(model =>
            new CommandNode(model.Name, model.Name, model.Name, MenuNodeKind.Selection))];
    }

    public static CommandNode? ResolveCurrent(CommandMenuState state)
    {
        var children = ResolveChildren(state);
        return children.Count == 0
            ? null
            : children[Math.Clamp(state.Index, 0, children.Count - 1)];
    }

    /// <summary>Caminho técnico exibido no cabeçalho ("/" na raiz).</summary>
    public static string PathLabel(CommandMenuState state) =>
        state.Path.Count == 0
            ? Cst.TuiText.Slash
            : Cst.TuiText.Slash + string.Join(Cst.TuiText.Slash, state.Path);

    public static bool SamePath(CommandMenuState before, CommandMenuState after) =>
        before.Path.Count == after.Path.Count &&
        before.Path.SequenceEqual(after.Path);

    private static CommandMenuState Query(CommandMenuState state, MenuQueryAction action)
    {
        if (!state.Open)
        {
            return state;
        }

        // O filtro recomeça do zero, como no menu da TUI OpenTUI.
        return state with { Query = action.Query, Index = 0 };
    }

    private static CommandMenuState Move(CommandMenuState state, int delta)
    {
        if (!state.Open)
        {
            return state;
        }

        var count = ResolveChildren(state).Count;
        if (count == 0)
        {
            return state with { Index = 0 };
        }

        var next = ((state.Index + delta) % count + count) % count;
        return state with { Index = next };
    }

    private static CommandMenuState Enter(CommandMenuState state)
    {
        if (!state.Open)
        {
            return state;
        }

        // FIX_TUI_MENU §6: no modo lista de modelos o Enter confirma o
        // modelo destacado (registra a troca pendente) — nunca desce na
        // árvore nem sai do menu.
        if (state.Models.InModelList)
        {
            return EnterModelList(state);
        }

        var node = ResolveCurrent(state);
        return node?.Kind switch
        {
            MenuNodeKind.Group => state with
            {
                Path = [.. state.Path, node.Segment],
                Query = string.Empty,
                Index = 0
            },
            MenuNodeKind.Selection => node.Source == MenuSelectionSource.LocalModels
                ? // FIX_TUI_MENU §6: "Selecionar modelo" vive dentro do
                  // menu — desce ao nó e solicita a listagem real (nova
                  // geração; o App consome ListingRequested e consulta o
                  // TurnService sem bloquear a interface).
                  state with
                  {
                      Path = [.. state.Path, node.Segment],
                      Query = string.Empty,
                      Index = 0,
                      Models = state.Models.RequestListing()
                  }
                : state with
                {
                    Open = false,
                    PendingSelection = node.Source,
                    Query = string.Empty
                },
            MenuNodeKind.Info => state with
            {
                Open = false,
                PendingInfo = node.Segment,
                Query = string.Empty
            },
            MenuNodeKind.Action => state with
            {
                Open = false,
                PendingAction = node.Action,
                Query = string.Empty
            },
            _ => state
        };
    }

    private static CommandMenuState Escape(CommandMenuState state)
    {
        if (!state.Open)
        {
            return state;
        }

        // FIX_TUI_MENU §6: Esc dentro da lista de modelos sai do modo e
        // volta um nível da árvore (ou fecha, na raiz). O fechamento na raiz
        // preserva a geração de requisições (FIX_TUI_MENU_CONT P1).
        if (state.Models.InModelList)
        {
            var models = state.Models.LeaveList();
            return state.Path.Count == 0
                ? CloseKeepingGeneration(state)
                : state with
                {
                    Models = models,
                    Path = [.. state.Path.Take(state.Path.Count - 1)],
                    Query = string.Empty,
                    Index = 0
                };
        }

        return state.Path.Count == 0
            ? CloseKeepingGeneration(state)
            : state with
            {
                Path = [.. state.Path.Take(state.Path.Count - 1)],
                Query = string.Empty,
                Index = 0
            };
    }

    /// <summary>
    /// Estado fechado canônico preservando a geração de requisições
    /// (FIX_TUI_MENU_CONT P1): sem requisição prévia (RequestId 0) mantém a
    /// identidade canônica <see cref="CommandMenuState.Closed"/>; com geração
    /// em voo, o RequestId é carregado para que fechar/reabrir o menu nunca o
    /// reutilize — uma resposta atrasada da geração encerrada continua
    /// descartável.
    /// </summary>
    private static CommandMenuState CloseKeepingGeneration(CommandMenuState state) =>
        state.Models.RequestId == 0
            ? CommandMenuState.Closed
            : CommandMenuState.Closed with { Models = state.Models.LeaveList() };

    /// <summary>
    /// Confirma o modelo destacado: registra a troca pendente
    /// (<see cref="MenuModelSelectedAction"/>), consumida uma única vez pelo
    /// App. Fora da fase Loaded (carregando/falha/lista vazia) não há o que
    /// confirmar — no-op observável.
    /// </summary>
    private static CommandMenuState EnterModelList(CommandMenuState state)
    {
        if (state.Models.Phase != MenuModelsPhase.Loaded)
        {
            return state;
        }

        var node = ResolveCurrent(state);
        return node is null
            ? state
            : Reduce(state, new MenuModelSelectedAction(node.Segment));
    }

    private static IReadOnlyList<CommandNode> Filter(
        IReadOnlyList<CommandNode> nodes,
        string query) =>
        string.IsNullOrEmpty(query)
            ? nodes
            : [
                .. nodes.Where(node =>
                    node.Label.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                    node.Command.Contains(query, StringComparison.OrdinalIgnoreCase))
            ];
}