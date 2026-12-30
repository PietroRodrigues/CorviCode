// Fluxo simulado de entrada para comandos diretos (FIX_TUI_MENU_CONT P1,
// Etapa 1): reproduz o wiring real em nível de estado puro — "/" abre o
// menu, cada caractere atualiza a pesquisa (OnInputValueChanged →
// MenuQueryAction com o texto após o prefixo), Enter é classificado por
// DirectCommandDecision (RunDirectCommand × ConfirmMenuItem) e Esc volta
// nível/fecha. Critério de aceitação do doc: comandos diretos e navegação
// do menu funcionam sem interferir um no outro, sem processamento duplo no
// mesmo Enter.
using Contracts.Protocol;
using CorviCode.Tui.State;
using Cst = Contracts.Constants.Constants;
using Xunit;

namespace Host.Tests;

public class DirectCommandFlowTests
{
    /// <summary>Valor do campo com o menu aberto ("/" + texto acumulado).</summary>
    private static string FieldValue(string typed) => Cst.TuiText.Slash + typed;

    /// <summary>
    /// Simula a digitação no campo: "/" abre o menu (SetInputSlash) e cada
    /// caractere seguinte estende o valor atualizando a pesquisa com o texto
    /// após o prefixo (o menu permanece aberto enquanto o valor começa com
    /// "/"; removê-lo fecha — par correspondente em
    /// <see cref="RemoverBarra_FechaOPainelDevolvendoEspacoAoChat"/>).
    /// </summary>
    private static CommandMenuState TypeInField(string typed)
    {
        var state = CommandMenu.Reduce(CommandMenuState.Closed, new MenuOpenAction());
        foreach (var character in typed)
        {
            state = CommandMenu.Reduce(state, new MenuQueryAction(state.Query + character));
        }

        return state;
    }

    // ------------------------------------------------ P1: comandos diretos

    [Theory]
    [InlineData("clear")]           // /clear — limpa o contexto
    [InlineData("help")]            // /help — mostra a ajuda
    [InlineData("sair")]            // /sair — encerra a aplicação
    [InlineData("exit")]            // /exit — encerra a aplicação
    [InlineData("model")]           // /model — abre a lista integrada
    [InlineData("model qwen3:4b")]  // /model <nome> — troca direta
    [InlineData("model 2")]         // /model <número> — troca direta
    [InlineData("CLEAR")]           // caixa tolerante (paridade com TryRunSlashCommand)
    [InlineData("Model Qwen3:4b")]
    public void ComandosDiretos_Reconhecidos_ExecutamEmVezDeConfirmarItem(string typed)
    {
        var state = TypeInField(typed);
        Assert.True(state.Open);

        var decisao = DirectCommandDecision.Evaluate(FieldValue(typed), state);

        Assert.Equal(DirectCommandResult.RunDirectCommand, decisao);
    }

    [Theory]
    [InlineData("")]                // só "/": raiz da árvore
    [InlineData("session")]         // pesquisa na árvore
    [InlineData("modelos")]         // caminho da árvore: não é "/model " (sem espaço)
    [InlineData("models")]          // quase-duplicidade de "/model"
    [InlineData("modelq")]          // sem espaço: pesquisa, não comando
    [InlineData("xyz")]             // pesquisa sem correspondência
    public void TextoQueNaoEComandoDireto_FicaComoPesquisa(string typed)
    {
        var state = TypeInField(typed);

        var decisao = DirectCommandDecision.Evaluate(FieldValue(typed), state);

        Assert.Equal(DirectCommandResult.ConfirmMenuItem, decisao);
    }

    [Fact]
    public void ComandoReconhecido_FechaOPainelEAExecucaoModelReabreComoLista()
    {
        // Sequência do App para comando reconhecido: CloseMenu (par
        // "fechar corretamente o painel quando necessário") + execução.
        var state = TypeInField("clear");
        Assert.Equal(DirectCommandResult.RunDirectCommand,
            DirectCommandDecision.Evaluate(FieldValue("clear"), state));

        var painelFechado = CommandMenu.Reduce(state, new MenuCloseAction());
        Assert.False(painelFechado.Open);

        // /model reabre o painel integrado no modo lista (OpenModelListMenu).
        var model = TypeInField("model");
        var fechado = CommandMenu.Reduce(model, new MenuCloseAction());
        var reaberto = CommandMenu.Reduce(
            CommandMenu.Reduce(fechado, new MenuOpenAction()),
            new MenuModelsRequestAction());

        Assert.True(reaberto.Open);
        Assert.True(reaberto.Models.InModelList);
        Assert.True(reaberto.Models.ListingRequested);
    }

    [Fact]
    public void RemoverBarra_FechaOPainelDevolvendoEspacoAoChat()
    {
        // Wiring do App (OnInputValueChanged): valor sem o prefixo "/" fecha
        // o menu imediatamente. Par correspondente em nível de estado:
        // MenuCloseAction — painel fechado, pendências zeradas (o chat
        // recupera o espaço via AnchorPanel no App).
        var state = TypeInField("session");
        Assert.True(state.Open);

        var fechado = CommandMenu.Reduce(state, new MenuCloseAction());

        Assert.False(fechado.Open);
        Assert.Equal(MenuModelsState.None, fechado.Models);
        Assert.Equal(MenuActionKind.None, fechado.PendingAction);
        Assert.Equal(MenuSelectionSource.None, fechado.PendingSelection);
        Assert.Equal(string.Empty, fechado.PendingInfo);
    }

    // ------------------------------------------------ P1: navegação intacta

    [Fact]
    public void FiltroSeguidoDeEnter_ConfirmaItemDestacado()
    {
        // Digita "session" + Enter: confirma o item destacado (grupo
        // "session", alcançado pela filtragem por comando) — não executa
        // comando algum.
        var state = TypeInField("session");
        Assert.Equal(DirectCommandResult.ConfirmMenuItem,
            DirectCommandDecision.Evaluate(FieldValue("session"), state));

        var confirmado = CommandMenu.Reduce(state, new MenuEnterAction());

        Assert.True(confirmado.Open);
        Assert.Equal(["session"], confirmado.Path);
        Assert.Equal(string.Empty, confirmado.Query);
    }

    [Fact]
    public void NavegacaoNormal_GruposOpcoesEEntradaNaListaDeModelos()
    {
        var state = TypeInField(string.Empty); // só "/": raiz

        // Grupo → grupo → seleção: descida normal, sem interferência.
        state = CommandMenu.Reduce(state, new MenuEnterAction());
        Assert.Equal(["modelos"], state.Path);

        state = CommandMenu.Reduce(state, new MenuEnterAction());
        Assert.Equal(["modelos", "model"], state.Path);

        state = CommandMenu.Reduce(state, new MenuEnterAction());
        Assert.Equal(["modelos", "model", "select"], state.Path);
        Assert.True(state.Models.InModelList);
        Assert.True(state.Models.ListingRequested);
    }

    [Fact]
    public void ListaDeModelos_EnterPertenceAoFluxoDeSelecao()
    {
        var state = TypeInField(string.Empty);
        state = CommandMenu.Reduce(state, new MenuEnterAction());
        state = CommandMenu.Reduce(state, new MenuEnterAction());
        state = CommandMenu.Reduce(state, new MenuEnterAction()); // modo lista
        Assert.True(state.Models.InModelList);

        // Mesmo com a pesquisa parecendo comando, no modo lista o Enter
        // pertence à seleção de modelos (contexto do menu respeitado).
        var emLista = CommandMenu.Reduce(state, new MenuQueryAction("clear"));
        Assert.Equal(DirectCommandResult.ConfirmMenuItem,
            DirectCommandDecision.Evaluate(FieldValue("clear"), emLista));

        // Pesquisa limpa: lista visível e Enter confirma o modelo
        // (troca pendente, menu aberto).
        var semFiltro = CommandMenu.Reduce(emLista, new MenuQueryAction(string.Empty));
        var carregada = CommandMenu.Reduce(semFiltro, new MenuModelsLoadedAction(
            [new ModelListEntry("qwen3:4b", null, null, null, true)],
            semFiltro.Models.RequestId));
        var confirmado = CommandMenu.Reduce(carregada, new MenuEnterAction());

        Assert.True(confirmado.Open);
        Assert.Equal("qwen3:4b", confirmado.Models.PendingSwitch);
    }

    [Fact]
    public void Esc_VoltaNiveisEFechaNaRaiz()
    {
        var state = TypeInField(string.Empty);
        state = CommandMenu.Reduce(state, new MenuEnterAction()); // modelos

        var voltou = CommandMenu.Reduce(state, new MenuEscapeAction());
        Assert.True(voltou.Open);
        Assert.Empty(voltou.Path);

        var fechou = CommandMenu.Reduce(voltou, new MenuEscapeAction());
        Assert.False(fechou.Open);
    }

    [Fact]
    public void EscNaListaDeModelos_VoltaParaArvoreMantendoNivelAnterior()
    {
        var state = TypeInField(string.Empty);
        state = CommandMenu.Reduce(state, new MenuEnterAction());
        state = CommandMenu.Reduce(state, new MenuEnterAction());
        state = CommandMenu.Reduce(state, new MenuEnterAction()); // modo lista

        var saiu = CommandMenu.Reduce(state, new MenuEscapeAction());

        Assert.True(saiu.Open);
        Assert.False(saiu.Models.InModelList);
        Assert.Equal(["modelos", "model"], saiu.Path);
    }
}