// Testes das abas de sessão: estado puro (equivalente a sessionTabs.ts).
using CorviCode.Tui.State;
using Xunit;

namespace CorviCode.Tui.Tests;

public class SessionTabsTests
{
    [Fact]
    public void CreateDraft_AtivaERegistraComoDraft()
    {
        var tabs = SessionTabs.CreateDraft(SessionTabsState.Empty, "sessao-1", "Nova");

        Assert.Equal("sessao-1", tabs.ActiveId);
        Assert.Contains("sessao-1", tabs.Drafts);
        Assert.Equal("Nova", tabs.LabelOf("sessao-1"));
    }

    [Fact]
    public void MaterializeDraft_RetiraFlagEDefineRotulo()
    {
        var draft = SessionTabs.CreateDraft(SessionTabsState.Empty, "sessao-1");
        var materialized = SessionTabs.MaterializeDraft(draft, "sessao-1", "primeiro prompt");

        Assert.DoesNotContain("sessao-1", materialized.Drafts);
        Assert.Equal("primeiro prompt", materialized.LabelOf("sessao-1"));
        Assert.False(materialized.IsDraft("sessao-1"));
    }

    [Fact]
    public void Close_UltimaAba_DeixaAtivaNula()
    {
        var draft = SessionTabs.CreateDraft(SessionTabsState.Empty, "sessao-1");
        var closed = SessionTabs.Close(draft, "sessao-1");

        Assert.Null(closed.ActiveId);
        Assert.Empty(closed.Tabs);
    }

    [Fact]
    public void Close_AbaAtiva_EscolheVizinha()
    {
        var tabs = SessionTabs.CreateDraft(SessionTabsState.Empty, "a");
        tabs = SessionTabs.OpenSession(tabs, "b", "B");

        var closed = SessionTabs.Close(tabs, "b");

        Assert.Equal("a", closed.ActiveId);
        Assert.DoesNotContain("b", closed.Labels.Keys);
    }

    [Fact]
    public void Cycle_VoltaAoInicioEEscolheVizinha()
    {
        var tabs = SessionTabs.CreateDraft(SessionTabsState.Empty, "a");
        tabs = SessionTabs.OpenSession(tabs, "b", "B");
        tabs = SessionTabs.OpenSession(tabs, "c", "C");
        // OpenSession ativa a última: aba ativa é "c".

        var next = SessionTabs.Cycle(tabs, 1);
        Assert.Equal("a", next.ActiveId);

        var afterNext = SessionTabs.Cycle(next, 1);
        Assert.Equal("b", afterNext.ActiveId);

        var previous = SessionTabs.Cycle(afterNext, -1);
        Assert.Equal("a", previous.ActiveId);

        var wrapped = SessionTabs.Cycle(tabs, -1);
        Assert.Equal("b", wrapped.ActiveId);
    }

    [Fact]
    public void Activate_SessaoInexistente_NaoAltera()
    {
        var tabs = SessionTabs.CreateDraft(SessionTabsState.Empty, "a");
        var same = SessionTabs.Activate(tabs, "nao-existe");

        Assert.Same(tabs, same);
    }

    [Theory]
    [InlineData("abc-123_XY", "abc-123_XY")]
    [InlineData("", null)]
    [InlineData("com espaço", null)]
    [InlineData("ponto.invalido!", null)]
    public void NormalizeSessionId_AceitaApenasPadraoSeguro(string raw, string? expected)
    {
        Assert.Equal(expected, SessionTabs.NormalizeSessionId(raw));
    }

    [Fact]
    public void ShortSessionId_TruncaComEllipsis()
    {
        var curto = "abc";
        var longo = new string('x', 20);

        Assert.Equal(curto, SessionTabs.ShortSessionId(curto));
        Assert.EndsWith("…", SessionTabs.ShortSessionId(longo));
    }
}