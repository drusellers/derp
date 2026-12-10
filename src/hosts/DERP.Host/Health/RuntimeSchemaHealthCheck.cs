using Microsoft.Extensions.Diagnostics.HealthChecks;
using Npgsql;
namespace DERP.Web.Health;
public sealed class RuntimeSchemaHealthCheck(NpgsqlDataSource source) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context,CancellationToken cancellationToken=default)
    {
        try
        {
            await using var connection=await source.OpenConnectionAsync(cancellationToken);
            await using var command=new NpgsqlCommand("""
                SELECT to_regclass('runtime.instances') IS NOT NULL AND to_regclass('scheduling.job_schedules') IS NOT NULL
                   AND to_regclass('scheduling.job_executions') IS NOT NULL AND to_regclass('quartz.qrtz_scheduler_state') IS NOT NULL
                """,connection);
            return await command.ExecuteScalarAsync(cancellationToken) is true ? HealthCheckResult.Healthy("Runtime schemas are present.")
                : HealthCheckResult.Unhealthy("Apply explicit deployment migrations before serving operational work.");
        }
        catch (NpgsqlException) { return HealthCheckResult.Unhealthy("Runtime storage cannot be reached."); }
    }
}
