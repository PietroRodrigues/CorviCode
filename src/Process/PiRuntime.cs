// Ponto único de composição do processo launcher. Dois modos: supervisão da
// TUI (padrão) e migração (--migrate). A TUI compõe o próprio host in-process;
// não há mais serviço local NDJSON (--serve) nem ponte stdio (--bridge).
using Contracts.Constants;
using Core.Abstractions;
using Harness.Configuration;
using Harness.DependencyInjection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Harness.Process;

public sealed class PiRuntime(CliArguments cli)
{
    public async Task<int> RunAsync(CancellationToken cancellationToken = default)
    {
        if (cli.Mode == CliMode.Migrate)
        {
            return await RunMigrationsAsync(cancellationToken);
        }

        return await new TuiProcessSupervisor().RunAsync(cancellationToken);
    }

    private async Task<int> RunMigrationsAsync(CancellationToken cancellationToken)
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            Args = cli.HostArgs,
            ContentRootPath = AppContext.BaseDirectory
        });

        var configuration = HostConfigurationLoader.Load(builder.Configuration);
        configuration.ConfigureLogging(builder.Logging);
        builder.Logging.AddConsole();

        builder.Services
            .AddPiHostCore(configuration);

        using var host = builder.Build();

        var logger = host.Services.GetRequiredService<ILoggerFactory>().CreateLogger<PiRuntime>();
        logger.LogInformation(Constants.Messages.LogMigrationsRunning);

        try
        {
            var runner = host.Services.GetRequiredService<IMigrationRunner>();
            await runner.RunAsync(cancellationToken);
            logger.LogInformation(Constants.Messages.LogMigrationsCompleted);
            return 0;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, Constants.Messages.LogMigrationsFailed);
            return 1;
        }
    }
}