// RF-04: fumaça de composição (BT-09) — o host in-process resolve o
// TurnService compartilhado (D2) e o TuiEventSink sem chamadas de rede.
using CorviCode.App;
using CorviCode.Tui.Services;
using Core.Abstractions;
using CorviCode.Configuration;
using CorviCode.DependencyInjection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace Host.Tests;

public class TurnServiceCompositionTests
{
    private static IHost BuildHost()
    {
        var builder = Microsoft.Extensions.Hosting.Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            ContentRootPath = AppContext.BaseDirectory
        });

        var configuration = HostConfigurationLoader.Load(builder.Configuration);

        builder.Services.AddSingleton<TuiEventSink>();
        builder.Services.AddSingleton<IEventSink>(
            provider => provider.GetRequiredService<TuiEventSink>());

        builder.Services
            .AddPiHostCore(configuration)
            .AddOllamaIntegration(configuration)
            .AddAgentTools(configuration);

        builder.Services.AddSingleton<Core.Engine.SessionOrchestratorRegistry>();
        builder.Services.AddSingleton<TurnService>();

        return builder.Build();
    }

    [Fact]
    public void Host_ResolveTurnServiceEComportamento()
    {
        using var host = BuildHost();

        var turns = host.Services.GetRequiredService<TurnService>();
        var sink = host.Services.GetRequiredService<TuiEventSink>();
        var registry = host.Services.GetRequiredService<Core.Engine.SessionOrchestratorRegistry>();

        Assert.NotNull(turns);
        Assert.NotNull(sink);
        Assert.NotNull(registry);

        // Modelo padrão vem da configuração (appsettings/Constants.Defaults).
        Assert.False(string.IsNullOrWhiteSpace(turns.DefaultModel));
        Assert.Equal(
            turns.DefaultModel,
            turns.ActiveModel("sessao-inexistente"));
    }

    [Fact]
    public void SinkEhOSingleEventSinkDoProcesso()
    {
        using var host = BuildHost();

        var sink = host.Services.GetRequiredService<TuiEventSink>();
        var viaInterface = host.Services.GetRequiredService<IEventSink>();

        Assert.Same(sink, viaInterface);
    }
}