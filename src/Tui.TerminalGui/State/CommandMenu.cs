// Menu "/" puro: árvore de comandos estilo menu de jogo + máquina de estados.
// Origem: src/Tui/src/constants/commandTree.ts + src/Tui/src/ui/commandMenuState.ts.
// Finalidade: navegação local testável; ações reais ficam pendentes no estado
// e são consumidas pelo App (convenção "pending" da TUI OpenTUI).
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
    SetDefaultModel
}

public enum MenuSelectionSource
{
    None,
    LocalModels,
    Providers,
    Agents,
    Appearances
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
                        Node("connect", Cst.TuiMenu.ProvidersConnect, "/modelos/providers/connect",
                            MenuNodeKind.Info),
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
                Node("subagents", Cst.TuiMenu.AgentsSubagents, "/agents/subagents",
                    MenuNodeKind.Info),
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
                    MenuNodeKind.Info),
                Node("compact", Cst.TuiMenu.SessionCompact, "/session/compact",
                    MenuNodeKind.Info),
                Node("fork", Cst.TuiMenu.SessionFork, "/session/fork",
                    MenuNodeKind.Info),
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
                    "theme",
                    Cst.TuiMenu.ThemeAppearance,
                    "/system/theme",
                    [
                        Node("colors", Cst.TuiMenu.ThemeColors, "/system/theme/colors",
                            MenuNodeKind.Selection, Source: MenuSelectionSource.Appearances),
                        Node("density", Cst.TuiMenu.ThemeDensity, "/system/theme/density",
                            MenuNodeKind.Info)
                    ]),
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

public sealed record CommandMenuState(
    bool Open,
    IReadOnlyList<string> Path,
    string Query,
    int Index,
    MenuActionKind PendingAction,
    MenuSelectionSource PendingSelection,
    string PendingInfo)
{
    public static CommandMenuState Closed { get; } = new(
        false,
        [],
        string.Empty,
        0,
        MenuActionKind.None,
        MenuSelectionSource.None,
        string.Empty);
}

public static class CommandMenu
{
    public static CommandMenuState Reduce(CommandMenuState state, CommandMenuAction action) =>
        action switch
        {
            MenuOpenAction => CommandMenuState.Closed with { Open = true },
            MenuQueryAction query => Query(state, query),
            MenuMoveAction move => Move(state, move.Delta),
            MenuEnterAction => Enter(state),
            MenuEscapeAction => Escape(state),
            MenuCloseAction => CommandMenuState.Closed,
            _ => state
        };

    /// <summary>Filho do nó atual (respeitando o caminho) após o filtro.</summary>
    public static IReadOnlyList<CommandNode> ResolveChildren(CommandMenuState state)
    {
        var nodes = CommandTree.Root;
        foreach (var segment in state.Path)
        {
            var match = nodes.FirstOrDefault(node => node.Segment == segment);
            nodes = match?.Children ?? [];
        }

        return Filter(nodes, state.Query);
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

        var node = ResolveCurrent(state);
        return node?.Kind switch
        {
            MenuNodeKind.Group => state with
            {
                Path = [.. state.Path, node.Segment],
                Query = string.Empty,
                Index = 0
            },
            MenuNodeKind.Selection => state with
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

        return state.Path.Count == 0
            ? CommandMenuState.Closed
            : state with
            {
                Path = [.. state.Path.Take(state.Path.Count - 1)],
                Query = string.Empty,
                Index = 0
            };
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