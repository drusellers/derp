using DERP.Abstractions.Scheduling;
using DERP.Scheduling;

namespace DERP.Host.Runtime.Scheduling;

/// <summary>Infrastructure-only entry: validate and establish system identity before any business-service resolution.</summary>
public sealed class JobExecutionScopes(IServiceScopeFactory scopes, JobRegistry registry, JobWorkerPrincipal principal)
{
    public async Task<AsyncServiceScope> Open(JobExecutionContext context, CancellationToken ct)
    {
        if (context.ExecutionId == Guid.Empty || context.ScheduleId.Value == Guid.Empty ||
            string.IsNullOrWhiteSpace(context.RuntimeInstanceId))
            throw new ArgumentException("Execution and runtime identities are required.");
        registry.ValidateParameters(context.JobKey, context.Parameters);
        var scope = scopes.CreateAsyncScope();
        try
        {
            var availability = scope.ServiceProvider.GetRequiredService<JobAvailability>();
            await availability.Require(registry.Get(context.JobKey).Definition, context.CompanyId, principal, true, ct);
            scope.ServiceProvider.GetRequiredService<JobExecutionIdentity>().Establish(principal, context);
            return scope;
        }
        catch { await scope.DisposeAsync(); throw; }
    }
}
