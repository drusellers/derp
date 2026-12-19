using DERP.Abstractions.Runtime;
using DERP.EventManagement;

namespace DERP.Host.Runtime.Events;

public sealed class EventsRuntimeRole : IRuntimeRole
{
    public string Key => "events";
    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddHostedService<AuthorizedEventRuntime>();
    }
}

/// <summary>An ungranted local-development role is idle, not an implicit service grant.</summary>
public sealed class AuthorizedEventRuntime(IServiceProvider provider, EventWorkerOptions options) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.AllowedOperations.Contains("events.workers.run", StringComparer.Ordinal))
        {
            Serilog.Log.Warning("Events role is idle: the explicit events.workers.run service grant is missing.");
            return;
        }
        using var origin = OperationExecution.BeginOrigin(OperationInterface.Event, OperationHost.Server);
        // Reuse the existing fenced engine and its graceful shutdown behavior.
        using var engine = ActivatorUtilities.CreateInstance<EventWorkerHostedService>(provider);
        await engine.StartAsync(stoppingToken);
        try { if (engine.ExecuteTask is { } task) await task; }
        finally
        {
            using var shutdown = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            await engine.StopAsync(shutdown.Token);
        }
    }
}
