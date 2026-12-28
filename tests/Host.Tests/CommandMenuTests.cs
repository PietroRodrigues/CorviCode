// Testes do menu "/" puro: árvore, filtro, navegação e pendências.
using CorviCode.Tui.State;
using Cst = Contracts.Constants.Constants;
using Xunit;

namespace Host.Tests;

public class CommandMenuTests
{
    private static CommandMenuState Opened(string query = "")
    {
        var state = CommandMenu.Reduce(CommandMenuState.Closed, new MenuOpenAction());
        return query.Length == 0
            ? state
            : CommandMenu.Reduce(state, new MenuQueryAction(query));
    }

    [Fact]
    public void Open_AbreNaRaizSemFiltro()
    {
        var state = Opened();

        Assert.True(state.Open);
        Assert.Empty(state.Path);
        Assert.Equal(CommandTree.Root.Count, CommandMenu.ResolveChildren(state).Count);
        Assert.Equal(Cst.TuiText.Slash, CommandMenu.PathLabel(state));
    }

    [Fact]
    public void Open_LimpaPendenciasAnteriores()
    {
        // /session/new deixa uma ação pendente; reabrir o menu zera tudo.
        var pending = Descend(["session", "new"]);
        var entered = CommandMenu.Reduce(pending, new MenuEnterAction());
        Assert.Equal(MenuActionKind.NewSession, entered.PendingAction);

        var reopened = CommandMenu.Reduce(entered, new MenuOpenAction());

        Assert.True(reopened.Open);
        Assert.Equal(MenuActionKind.None, reopened.PendingAction);
        Assert.Equal(MenuSelectionSource.None, reopened.PendingSelection);
        Assert.Equal(string.Empty, reopened.PendingInfo);
    }

    [Fact]
    public void Query_FiltraPorRotuloEComando()
    {
        var state = Opened("model");

        // "/modelos/model" e rótulos com "Model" permanecem; "Sessões" sai.
        Assert.All(
            CommandMenu.ResolveChildren(state),
            node => Assert.Contains("model", node.Label + node.Command,
                StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(
            CommandMenu.ResolveChildren(state),
            node => node.Segment == "session");
    }

    [Fact]
    public void Query_FiltroSemCorrespondencia_DeixaListaVazia()
    {
        var state = Opened("zzz-inexistente");

        Assert.Empty(CommandMenu.ResolveChildren(state));
        Assert.Null(CommandMenu.ResolveCurrent(state));
    }

    [Fact]
    public void Move_AlternaIndexEEscoada()
    {
        var state = Opened();
        var count = CommandTree.Root.Count;

        var last = CommandMenu.Reduce(state, new MenuMoveAction(count));
        Assert.Equal(0, last.Index);

        var previous = CommandMenu.Reduce(last, new MenuMoveAction(-1));
        Assert.Equal(count - 1, previous.Index);

        var down = CommandMenu.Reduce(state, new MenuMoveAction(1));
        Assert.Equal(1, down.Index);
    }

    [Fact]
    public void Enter_EmGrupo_DesceENormalizaFiltro()
    {
        var state = CommandMenu.Reduce(Opened("modelos"), new MenuEnterAction());

        Assert.True(state.Open);
        Assert.Equal(["modelos"], state.Path);
        Assert.Equal(string.Empty, state.Query);
        Assert.Equal(0, state.Index);
        Assert.Equal("/modelos", CommandMenu.PathLabel(state));
    }

    [Fact]
    public void Enter_EmAcao_MarcaPendenciaEFecha()
    {
        // Raiz: modelos/agents/session/system/exit — desce até /session/new.
        var state = Descend(["session", "new"]);

        var entered = CommandMenu.Reduce(state, new MenuEnterAction());

        Assert.False(entered.Open);
        Assert.Equal(MenuActionKind.NewSession, entered.PendingAction);
    }

    [Fact]
    public void Enter_EmSelecao_MarcaFonteEFecha()
    {
        var state = Descend(["modelos", "model", "select"]);

        var entered = CommandMenu.Reduce(state, new MenuEnterAction());

        Assert.False(entered.Open);
        Assert.Equal(MenuSelectionSource.LocalModels, entered.PendingSelection);
        Assert.Equal(MenuActionKind.None, entered.PendingAction);
    }

    [Fact]
    public void Enter_EmInfo_MarcaSegmentoEFecha()
    {
        var state = Descend(["session", "context"]);

        var entered = CommandMenu.Reduce(state, new MenuEnterAction());

        Assert.False(entered.Open);
        Assert.Equal("context", entered.PendingInfo);
    }

    [Fact]
    public void Enter_EmRename_MarcaPendenciaDeRenomear()
    {
        // BT-05c: /session/rename virou Action (renomeia a sessão ativa via
        // TurnService.RenameSessionAsync); na referência WIP era apenas Info.
        var state = Descend(["session", "rename"]);
        var node = CommandMenu.ResolveChildren(state)
            .Single(candidate => candidate.Segment == "rename");
        Assert.Equal(MenuNodeKind.Action, node.Kind);

        var entered = CommandMenu.Reduce(state, new MenuEnterAction());

        Assert.False(entered.Open);
        Assert.Equal(MenuActionKind.RenameSession, entered.PendingAction);
    }

    [Fact]
    public void Enter_Quit_MarcaPendenciaDeSair()
    {
        var state = Descend(["exit", "quit"]);

        var entered = CommandMenu.Reduce(state, new MenuEnterAction());

        Assert.Equal(MenuActionKind.Quit, entered.PendingAction);
    }

    [Fact]
    public void Enter_SemItensFiltrados_NaoAltera()
    {
        var state = Opened("zzz-inexistente");
        var entered = CommandMenu.Reduce(state, new MenuEnterAction());

        Assert.Same(state, entered);
    }

    [Fact]
    public void Escape_SobeUmNivelMantendoAberto()
    {
        var state = Descend(["modelos", "model"]);
        var escaped = CommandMenu.Reduce(state, new MenuEscapeAction());

        Assert.True(escaped.Open);
        Assert.Equal(["modelos"], escaped.Path);
        Assert.Equal(string.Empty, escaped.Query);
    }

    [Fact]
    public void Escape_NaRaiz_FechaMenu()
    {
        var escaped = CommandMenu.Reduce(Opened(), new MenuEscapeAction());

        Assert.False(escaped.Open);
        Assert.Empty(escaped.Path);
    }

    [Fact]
    public void Close_FechaZerandoTudo()
    {
        var state = Descend(["system", "keys"]);
        var closed = CommandMenu.Reduce(state, new MenuCloseAction());

        Assert.Same(CommandMenuState.Closed, closed);
    }

    [Fact]
    public void Arvore_NosRemovidosPorDecisao_NaoExistem()
    {
        // BT-01 (ApiKeyModal é ficção), BT-04 (themes/agents fake) e
        // BT-05d (compact/fork sem API no Core) — docs/BacklogTUI.md §5/§9.4.
        var commands = new List<string>();
        Collect(CommandTree.Root, commands);

        foreach (var removed in new[]
        {
            "/modelos/providers/connect",
            "/agents/subagents",
            "/system/theme/colors",
            "/system/theme/density",
            "/session/compact",
            "/session/fork"
        })
        {
            Assert.DoesNotContain(removed, commands, StringComparer.Ordinal);
        }
    }

    [Fact]
    public void Arvore_FontesDeSelecao_RemovidasDesapareceram()
    {
        // Appearances era source fake (BT-04): o enum nem deve mais tê-la.
        Assert.DoesNotContain(
            "Appearances",
            Enum.GetNames<MenuSelectionSource>(),
            StringComparer.Ordinal);
    }

    [Fact]
    public void ResolveCurrent_RespeitaFiltroEAbaixaIndexo()
    {
        var state = Opened("modelos");
        var children = CommandMenu.ResolveChildren(state);

        var current = CommandMenu.ResolveCurrent(state with { Index = 99 });
        Assert.NotNull(current);
        Assert.Equal(children[Math.Min(99, children.Count - 1)].Segment, current!.Segment);
    }

    [Fact]
    public void PathLabel_AposDescer_MostraCaminhoTecnico()
    {
        // Descend só percorre grupos; "endpoint" é folha (Info) e fecharia o menu.
        var state = Descend(["modelos", "local-models"]);

        Assert.Equal("/modelos/local-models", CommandMenu.PathLabel(state));
    }

    [Fact]
    public void SamePath_ComparaProfundidadeEConteudo()
    {
        var raiz = Opened();
        var session = Descend(["session"]);
        var system = Descend(["system"]);

        Assert.True(CommandMenu.SamePath(raiz, raiz));
        Assert.True(CommandMenu.SamePath(raiz, CommandMenu.Reduce(raiz, new MenuOpenAction())));
        Assert.False(CommandMenu.SamePath(raiz, session));
        Assert.False(CommandMenu.SamePath(session, system));
    }

    [Fact]
    public void Arvore_TodosOsComandosSaoUnicosEPrefixados()
    {
        var commands = new List<string>();
        Collect(CommandTree.Root, commands);

        Assert.Equal(commands.Count, commands.Distinct(StringComparer.Ordinal).Count());
        Assert.All(commands, command => Assert.StartsWith("/", command, StringComparison.Ordinal));
    }

    private static CommandMenuState Descend(IReadOnlyList<string> segments)
    {
        var state = Opened();
        foreach (var segment in segments)
        {
            // Garante que o alvo está visível antes de descer.
            state = CommandMenu.Reduce(state, new MenuQueryAction(string.Empty));
            var index = CommandMenu.ResolveChildren(state)
                .ToList()
                .FindIndex(node => node.Segment == segment);
            Assert.True(index >= 0, $"segmento '{segment}' não encontrado na árvore");
            state = CommandMenu.Reduce(
                state with { Index = index }, new MenuEnterAction());
        }

        return state;
    }

    private static void Collect(IReadOnlyList<CommandNode> nodes, List<string> commands)
    {
        foreach (var node in nodes)
        {
            commands.Add(node.Command);
            if (node.Children is not null)
            {
                Collect(node.Children, commands);
            }
        }
    }
}