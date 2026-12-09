using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace DERP.EventManagement;

/// <summary>Opt-in continuous loop. No migration/schema creation, business documents, or user impersonation.</summary>
public sealed class EventWorkerHostedService(IServiceScopeFactory scopes, EventWorkerOptions options, ILogger<EventWorkerHostedService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("Event consumer service {ActorId} starting with concurrency {Concurrency}.", options.ActorId, options.Concurrency);
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await using var scope = scopes.CreateAsyncScope();
                    await scope.ServiceProvider.GetRequiredService<EventDispatcher>().Drain(new(options.Concurrency, 1800), stoppingToken);
                }
                catch (Npgsql.NpgsqlException error) when (error.IsTransient)
                {
                    logger.LogWarning("Transient event polling failure ({ErrorType}); retrying after the poll interval.", error.GetType().Name);
                }
                await Task.Delay(options.PollInterval, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
    }
}
