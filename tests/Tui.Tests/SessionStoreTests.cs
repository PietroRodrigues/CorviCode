// Testes do store reativo puro: evento + snapshot, sem UI.
using CorviCode.Tui.State;
using Xunit;

namespace CorviCode.Tui.Tests;

public class SessionStoreTests
{
    [Fact]
    public void Dispatch_EstadoMudado_DisparaStateChanged()
    {
        var store = new SessionStore();
        var fired = 0;
        store.StateChanged += _ => fired++;

        store.Dispatch(new SubmitAction("turn-1", "olá"));

        Assert.Equal(1, fired);
        Assert.Equal("turn-1", store.ActiveRequest);
        Assert.True(store.Busy);
    }

    [Fact]
    public void Dispatch_EstadoIdentico_NaoDisparaEvento()
    {
        var store = new SessionStore();
        var fired = 0;
        store.StateChanged += _ => fired++;

        // Delta para correlação inativa: o redutor devolve a mesma instância.
        store.Dispatch(new StreamDeltaAction("outra", "texto"));

        Assert.Equal(0, fired);
    }

    [Fact]
    public void ReplaceState_DisparaStateChanged()
    {
        var store = new SessionStore();
        var fired = 0;
        store.StateChanged += _ => fired++;

        store.ReplaceState(SessionState.Initial with { Status = "x" });

        Assert.Equal(1, fired);
        Assert.Equal("x", store.State.Status);
    }

    [Fact]
    public void IsActive_EIsAwaitingDone_ReflexamOEstado()
    {
        var store = new SessionStore();
        store.Dispatch(new SubmitAction("turn-1", "olá"));

        Assert.True(store.IsActive("turn-1"));
        Assert.True(store.IsAwaitingDone("turn-1"));
        Assert.False(store.IsActive("outra"));
    }
}