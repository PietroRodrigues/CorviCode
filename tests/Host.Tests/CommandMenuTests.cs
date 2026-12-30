// Testes do menu "/" puro: árvore, filtro, navegação e pendências.
// FIX_TUI_MENU §6: máquina de estados da seleção de modelos dentro do menu
// (geração de solicitação, carregamento, erro, troca pendente de consumo
// único) — tudo em reducer puro, sem UI nem I/O.
using Contracts.Protocol;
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
        // FIX_TUI_MENU §6: LocalModels não sai mais do menu (a seleção de
        // modelos vive dentro dele — ver testes Models_* abaixo); a
        // pendência de seleção permanece para as demais fontes.
        var noGrupo = Descend(["modelos", "providers"]);
        Assert.Equal("list", CommandMenu.ResolveCurrent(noGrupo)!.Segment);

        var entered = CommandMenu.Reduce(noGrupo, new MenuEnterAction());

        Assert.False(entered.Open);
        Assert.Equal(MenuSelectionSource.Providers, entered.PendingSelection);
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
    public void Arvore_FuncionalidadesSemIntegracaoReal_PendenciamEmBreveNoApp()
    {
        // Trava da auditoria FIX_TUI_MENU §7: estes quatro nós não têm
        // integração real (não há troca de provider/agente no Core, não há
        // persistência de modelo padrão nem download no produto). O App os
        // apresenta como "Em breve" e nunca simula a operação. Quando
        // integração real existir, handler e este teste são atualizados
        // juntos.
        var nodes = new List<CommandNode>();
        CollectNodes(CommandTree.Root, nodes);

        var providers = nodes.Single(node => node.Command == "/modelos/providers/list");
        Assert.Equal(MenuNodeKind.Selection, providers.Kind);
        Assert.Equal(MenuSelectionSource.Providers, providers.Source);

        var agents = nodes.Single(node => node.Command == "/agents/switch");
        Assert.Equal(MenuNodeKind.Selection, agents.Kind);
        Assert.Equal(MenuSelectionSource.Agents, agents.Source);

        var setDefault = nodes.Single(node => node.Command == "/modelos/model/default");
        Assert.Equal(MenuNodeKind.Action, setDefault.Kind);
        Assert.Equal(MenuActionKind.SetDefaultModel, setDefault.Action);

        var pull = nodes.Single(node => node.Command == "/modelos/local-models/pull");
        Assert.Equal(MenuNodeKind.Info, pull.Kind);
        Assert.Equal("pull", pull.Segment);
    }

    [Fact]
    public void Arvore_TodosOsComandosSaoUnicosEPrefixados()
    {
        var commands = new List<string>();
        Collect(CommandTree.Root, commands);

        Assert.Equal(commands.Count, commands.Distinct(StringComparer.Ordinal).Count());
        Assert.All(commands, command => Assert.StartsWith("/", command, StringComparison.Ordinal));
    }

    // ------------------------------------------------- FIX_TUI_MENU §6

    private static ModelListEntry Model(string name, bool active = false) =>
        new(name, 4L * 1024 * 1024 * 1024, "Q4_K_M", "qwen3", active);

    /// <summary>
    /// Estado "seleção de modelos confirmada na árvore e listagem em voo":
    /// desce até /modelos/model, confirma "select" (solicita listagem),
    /// consome a solicitação (papel do App) e conclui com os modelos dados.
    /// </summary>
    private static CommandMenuState ModelListLoaded(params ModelListEntry[] models)
    {
        var state = Descend(["modelos", "model"]);
        state = CommandMenu.Reduce(state, new MenuEnterAction());
        state = CommandMenu.Reduce(state, new MenuModelsRequestConsumedAction());
        return CommandMenu.Reduce(
            state,
            new MenuModelsLoadedAction(models, state.Models.RequestId));
    }

    [Fact]
    public void Models_EnterEmSelecaoLocal_ModoListaSolicitado()
    {
        var noGrupo = Descend(["modelos", "model"]);
        Assert.Equal("select", CommandMenu.ResolveCurrent(noGrupo)!.Segment);

        var entered = CommandMenu.Reduce(noGrupo, new MenuEnterAction());

        // O fluxo vive dentro do menu: não fecha, desce ao nó e pede a
        // listagem real (nova geração).
        Assert.True(entered.Open);
        Assert.Equal(["modelos", "model", "select"], entered.Path);
        Assert.True(entered.Models.InModelList);
        Assert.True(entered.Models.ListingRequested);
        Assert.Equal(MenuModelsPhase.Loading, entered.Models.Phase);
        Assert.Equal(1, entered.Models.RequestId);
        Assert.Equal(string.Empty, entered.Query);
        Assert.Equal(0, entered.Index);
        Assert.Equal(MenuSelectionSource.None, entered.PendingSelection);
    }

    [Fact]
    public void Models_DirectRequest_AbreMenuJaEmCarregamento()
    {
        // /model (fluxo direto do App): abre o menu integrado já na lista.
        var state = CommandMenu.Reduce(
            CommandMenuState.Closed, new MenuModelsRequestAction());

        Assert.True(state.Open);
        Assert.True(state.Models.InModelList);
        Assert.Equal(MenuModelsPhase.Loading, state.Models.Phase);
        Assert.True(state.Models.ListingRequested);
    }

    [Fact]
    public void Models_Carregando_SemNosNavegaveisENoOp()
    {
        var state = Descend(["modelos", "model"]);
        var loading = CommandMenu.Reduce(state, new MenuEnterAction());

        Assert.Empty(CommandMenu.ResolveChildren(loading));
        Assert.Same(loading, CommandMenu.Reduce(loading, new MenuEnterAction()));

        // Move sobre lista vazia mantém o índice em 0 (estado equivalente —
        // sem nó inexistente para apontar).
        Assert.Equal(loading, CommandMenu.Reduce(loading, new MenuMoveAction(1)));
    }

    [Fact]
    public void Models_Carregada_ItensNavegaveisEEscopoCircular()
    {
        var state = ModelListLoaded(Model("a"), Model("b", true));

        var children = CommandMenu.ResolveChildren(state);
        Assert.Equal(2, children.Count);
        Assert.Equal("a", children[0].Segment);

        var moved = CommandMenu.Reduce(state, new MenuMoveAction(1));
        Assert.Equal(1, moved.Index);

        // Índice circular: nunca aponta para opção inexistente.
        var wrapped = CommandMenu.Reduce(moved, new MenuMoveAction(1));
        Assert.Equal(0, wrapped.Index);
    }

    [Fact]
    public void Models_Carregada_EnterRegistraTrocaPendenteMenuAberto()
    {
        var state = ModelListLoaded(Model("a"), Model("b", true));
        var moved = CommandMenu.Reduce(state, new MenuMoveAction(1));

        var entered = CommandMenu.Reduce(moved, new MenuEnterAction());

        // A troca fica pendente para o App consumir; o menu NÃO fecha nem
        // vira um seletor independente.
        Assert.True(entered.Open);
        Assert.Equal("b", entered.Models.PendingSwitch);
    }

    [Fact]
    public void Models_TrocaPendenteConsumidaUnaVez()
    {
        var state = ModelListLoaded(Model("m1"));
        var withPending = CommandMenu.Reduce(state, new MenuEnterAction());
        Assert.Equal("m1", withPending.Models.PendingSwitch);

        var consumed = CommandMenu.Reduce(
            withPending, new MenuModelSwitchConsumedAction());
        Assert.Null(consumed.Models.PendingSwitch);

        // Segunda consume: no-op observável.
        var twice = CommandMenu.Reduce(
            consumed, new MenuModelSwitchConsumedAction());
        Assert.Same(consumed, twice);
    }

    [Fact]
    public void Models_SolicitacaoConsumidaUnaVez()
    {
        var state = Descend(["modelos", "model"]);
        var requested = CommandMenu.Reduce(state, new MenuEnterAction());
        Assert.True(requested.Models.ListingRequested);

        var consumed = CommandMenu.Reduce(
            requested, new MenuModelsRequestConsumedAction());
        Assert.False(consumed.Models.ListingRequested);

        var twice = CommandMenu.Reduce(
            consumed, new MenuModelsRequestConsumedAction());
        Assert.Same(consumed, twice);
    }

    [Fact]
    public void Models_RespostaAtrasada_GeracaoAntigaDescartada()
    {
        var state = Descend(["modelos", "model"]);
        state = CommandMenu.Reduce(state, new MenuEnterAction());   // geração 1
        state = CommandMenu.Reduce(state, new MenuModelsRequestConsumedAction());
        state = CommandMenu.Reduce(state, new MenuModelsRequestAction()); // geração 2

        // Resposta atrasada da geração 1: descartada (mesma referência).
        var stale = CommandMenu.Reduce(
            state, new MenuModelsLoadedAction([Model("antigo")], 1));
        Assert.Same(state, stale);

        // Resposta da geração corrente: aplicada.
        var fresh = CommandMenu.Reduce(
            state, new MenuModelsLoadedAction([Model("novo", true)], 2));
        Assert.Equal(MenuModelsPhase.Loaded, fresh.Models.Phase);
        Assert.Single(fresh.Models.Items);
    }

    [Fact]
    public void Models_FalhaCorrente_MensagemLegivelESemItens()
    {
        var state = Descend(["modelos", "model"]);
        state = CommandMenu.Reduce(state, new MenuEnterAction());
        state = CommandMenu.Reduce(state, new MenuModelsRequestConsumedAction());

        var failed = CommandMenu.Reduce(
            state, new MenuModelsFailedAction("backend indisponível", 1));

        Assert.Equal(MenuModelsPhase.Failed, failed.Models.Phase);
        Assert.Equal("backend indisponível", failed.Models.Error);
        Assert.Empty(failed.Models.Items);
        Assert.True(failed.Open); // a TUI não encerra nem congela
    }

    [Fact]
    public void Models_FalhaAtrasada_Ignorada()
    {
        var state = Descend(["modelos", "model"]);
        state = CommandMenu.Reduce(state, new MenuEnterAction());
        state = CommandMenu.Reduce(state, new MenuModelsRequestConsumedAction());
        state = CommandMenu.Reduce(state, new MenuModelsRequestAction()); // geração 2

        var stale = CommandMenu.Reduce(state, new MenuModelsFailedAction("velha", 1));
        Assert.Same(state, stale);
    }

    // ------------------------------- FIX_TUI_MENU_CONT P1: geração monotônica

    [Fact]
    public void Models_FecharEReabrir_GeracaoNaoEReutilizada_RegressaoDos9Passos()
    {
        // Sequência obrigatória do FIX_TUI_MENU_CONT §3 (P1 requisições):
        // 1-2. Abrir a primeira listagem e capturar sua identificação.
        var state = Descend(["modelos", "model"]);
        state = CommandMenu.Reduce(state, new MenuEnterAction());
        var primeira = state.Models.RequestId;
        Assert.Equal(1, primeira);
        state = CommandMenu.Reduce(state, new MenuModelsRequestConsumedAction());

        // 3. Fechar o menu.
        var fechado = CommandMenu.Reduce(state, new MenuCloseAction());
        Assert.False(fechado.Open);

        // 4-5. Reabrir a listagem: nova identificação, DIFERENTE da anterior.
        var reaberto = CommandMenu.Reduce(fechado, new MenuModelsRequestAction());
        Assert.True(reaberto.Open);
        Assert.NotEqual(primeira, reaberto.Models.RequestId);
        Assert.Equal(2, reaberto.Models.RequestId);

        // 6-7. Entregar a resposta ANTIGA (geração 1): o estado permanece
        // inalterado (mesma referência — nada foi aplicado).
        var antiga = CommandMenu.Reduce(
            reaberto, new MenuModelsLoadedAction([Model("velho")], primeira));
        Assert.Same(reaberto, antiga);

        // 8-9. Entregar a resposta NOVA (geração 2): somente ela é aplicada.
        var nova = CommandMenu.Reduce(
            reaberto, new MenuModelsLoadedAction([Model("novo", true)], 2));
        Assert.Equal(MenuModelsPhase.Loaded, nova.Models.Phase);
        var item = Assert.Single(nova.Models.Items);
        Assert.Equal("novo", item.Name);
    }

    [Fact]
    public void Models_FalhaAntigaAposNovaRequisicao_Descartada()
    {
        var state = Descend(["modelos", "model"]);
        state = CommandMenu.Reduce(state, new MenuEnterAction());   // geração 1
        state = CommandMenu.Reduce(state, new MenuModelsRequestConsumedAction());
        var fechado = CommandMenu.Reduce(state, new MenuCloseAction());
        state = CommandMenu.Reduce(fechado, new MenuModelsRequestAction()); // geração 2

        // Resposta de FALHA atrasada da geração encerrada: descartada.
        var falhaAntiga = CommandMenu.Reduce(
            state, new MenuModelsFailedAction("velha", 1));
        Assert.Same(state, falhaAntiga);

        // A falha da geração corrente é aplicada normalmente.
        var falhaNova = CommandMenu.Reduce(
            state, new MenuModelsFailedAction("corrente", 2));
        Assert.Equal(MenuModelsPhase.Failed, falhaNova.Models.Phase);
        Assert.Equal("corrente", falhaNova.Models.Error);
    }

    [Fact]
    public void Models_FechamentoDuranteCarregamentoViaCloseMenu_NovaGeracaoNaReabertura()
    {
        var state = Descend(["modelos", "model"]);
        state = CommandMenu.Reduce(state, new MenuEnterAction());   // geração 1
        state = CommandMenu.Reduce(state, new MenuModelsRequestConsumedAction());

        // Fecha o menu DURANTE o carregamento via MenuCloseAction (cenário
        // do doc; a variante Esc já é coberta por
        // Models_FechamentoDuranteCarregamento_RespostaAtrasadaDescartada).
        var fechado = CommandMenu.Reduce(state, new MenuCloseAction());
        Assert.False(fechado.Open);
        Assert.False(fechado.Models.InModelList);

        // A resposta da geração em voo não reabre nem sobrescreve nada.
        var atrasada = CommandMenu.Reduce(
            fechado, new MenuModelsLoadedAction([Model("velho")], 1));
        Assert.Same(fechado, atrasada);

        // Reabertura rápida: geração NOVA (a de 1 segue morta para sempre).
        var reaberto = CommandMenu.Reduce(fechado, new MenuModelsRequestAction());
        Assert.Equal(2, reaberto.Models.RequestId);
        var mesmaAtrasada = CommandMenu.Reduce(
            reaberto, new MenuModelsLoadedAction([Model("velho")], 1));
        Assert.Same(reaberto, mesmaAtrasada);
    }

    [Fact]
    public void Models_FechimentoNaRaizViaEscape_PreservaGeracao()
    {
        // /model direto: abre o menu já no modo lista na RAIZ (Path vazio) —
        // Esc na raiz fecha; a geração precisa sobreviver ao fechamento.
        var state = CommandMenu.Reduce(
            CommandMenuState.Closed, new MenuModelsRequestAction());
        var primeira = state.Models.RequestId;
        Assert.Equal(1, primeira);

        var fechado = CommandMenu.Reduce(state, new MenuEscapeAction());
        Assert.False(fechado.Open);

        // Reabertura: identificador novo; a resposta da geração 1 é morta.
        var reaberto = CommandMenu.Reduce(fechado, new MenuModelsRequestAction());
        Assert.Equal(2, reaberto.Models.RequestId);

        var atrasada = CommandMenu.Reduce(
            reaberto, new MenuModelsLoadedAction([Model("velho")], 1));
        Assert.Same(reaberto, atrasada);
    }

    [Fact]
    public void Models_ListaVazia_EnterNoOp()
    {
        var state = ModelListLoaded();

        Assert.Empty(CommandMenu.ResolveChildren(state));
        Assert.Same(state, CommandMenu.Reduce(state, new MenuEnterAction()));
    }

    [Fact]
    public void Models_Filtro_FiltraPorNomeEReiniciaIndice()
    {
        var state = ModelListLoaded(Model("qwen3:4b"), Model("llama3:8b"));

        var filtered = CommandMenu.Reduce(state, new MenuQueryAction("qwen"));

        Assert.Equal(0, filtered.Index);
        var children = CommandMenu.ResolveChildren(filtered);
        Assert.Single(children);
        Assert.Equal("qwen3:4b", children[0].Segment);
    }

    [Fact]
    public void Models_Escape_SaiDaListaVoltaUmNivelDaArvore()
    {
        var state = ModelListLoaded(Model("a"), Model("b"));

        var escaped = CommandMenu.Reduce(state, new MenuEscapeAction());

        Assert.True(escaped.Open);
        Assert.Equal(["modelos", "model"], escaped.Path);
        Assert.Equal(MenuModelsPhase.None, escaped.Models.Phase);
        Assert.False(escaped.Models.InModelList);
        // A árvore voltou a navegar normalmente.
        Assert.Equal(3, CommandMenu.ResolveChildren(escaped).Count);
    }

    [Fact]
    public void Models_EscapeNaRaiz_FechaMenuZerandoEstado()
    {
        var state = CommandMenu.Reduce(
            CommandMenuState.Closed, new MenuModelsRequestAction());

        var closed = CommandMenu.Reduce(state, new MenuEscapeAction());

        Assert.False(closed.Open);

        // FIX_TUI_MENU_CONT P1: o estado da lista é zerado, mas a GERAÇÃO é
        // preservada — reabrir nunca reutiliza o identificador (antes deste
        // contrato, fechar/devolver None reiniciava o RequestId em 0 e uma
        // resposta atrasada da geração encerrada era aceita como válida).
        Assert.Equal(MenuModelsPhase.None, closed.Models.Phase);
        Assert.Empty(closed.Models.Items);
        Assert.False(closed.Models.ListingRequested);
        Assert.Null(closed.Models.PendingSwitch);
        Assert.Equal(state.Models.RequestId, closed.Models.RequestId);
    }

    [Fact]
    public void Models_Open_ReiniciaEstadoDaLista()
    {
        var state = ModelListLoaded(Model("m1"));

        var reopened = CommandMenu.Reduce(state, new MenuOpenAction());

        Assert.True(reopened.Open);
        Assert.Empty(reopened.Path);

        // FIX_TUI_MENU_CONT P1: a lista reinicia, a geração é preservada.
        Assert.Equal(MenuModelsPhase.None, reopened.Models.Phase);
        Assert.Empty(reopened.Models.Items);
        Assert.Equal(state.Models.RequestId, reopened.Models.RequestId);
    }

    [Fact]
    public void Models_FechamentoDuranteCarregamento_RespostaAtrasadaDescartada()
    {
        var state = Descend(["modelos", "model"]);
        state = CommandMenu.Reduce(state, new MenuEnterAction());   // geração 1
        state = CommandMenu.Reduce(state, new MenuModelsRequestConsumedAction());

        // Usuário sai da lista durante o carregamento (Esc).
        var saiu = CommandMenu.Reduce(state, new MenuEscapeAction());
        Assert.False(saiu.Models.InModelList);

        // Resposta da geração abandonada: descartada — não reabre nem
        // sobrescreve nada (o App também guarda via InvokeFromBackground).
        var atrasada = CommandMenu.Reduce(
            saiu, new MenuModelsLoadedAction([Model("velho")], 1));
        Assert.Same(saiu, atrasada);
    }

    [Fact]
    public void Models_TrocaPendenteSobreviveSoAteConsumoENovaGeracaoALimpa()
    {
        var state = ModelListLoaded(Model("m1"));
        var withPending = CommandMenu.Reduce(state, new MenuEnterAction());

        // Nova geração de listagem: a troca pendente antiga é descartada.
        var nova = CommandMenu.Reduce(
            withPending, new MenuModelsRequestAction());

        Assert.Null(nova.Models.PendingSwitch);
        Assert.Equal(MenuModelsPhase.Loading, nova.Models.Phase);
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

    private static void CollectNodes(
        IReadOnlyList<CommandNode> nodes,
        List<CommandNode> collected)
    {
        foreach (var node in nodes)
        {
            collected.Add(node);
            if (node.Children is not null)
            {
                CollectNodes(node.Children, collected);
            }
        }
    }
}