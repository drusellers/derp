using DERP.Abstractions.Runtime;
using DERP.RuntimeManagement;

namespace DERP.Host.Runtime;

public sealed class RuntimeHeartbeatService(IRuntimeContext runtime, RuntimeHeartbeatOptions options,
    IServiceScopeFactory scopes) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var version = typeof(HostApplication).Assembly.GetName().Version?.ToString() ?? "unknown";
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
                    timeout.CancelAfter(TimeSpan.FromSeconds(5));
                    await using var scope = scopes.CreateAsyncScope();
                    await scope.ServiceProvider.GetRequiredService<RuntimeHeartbeat>()
                        .Record(runtime.InstanceId, Environment.MachineName, version, runtime.ActiveRoles, timeout.Token);
                }
                catch (OperationCanceledException) when (!stoppingToken.IsCancellationRequested)
                { Serilog.Log.Warning("Runtime heartbeat timed out; availability will expire if storage stays unavailable."); }
                catch (Npgsql.NpgsqlException error)
                { Serilog.Log.Warning("Runtime heartbeat storage is unavailable ({Category}); readiness must be checked separately.", error.GetType().Name); }
                await Task.Delay(options.Interval, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
    }
}
