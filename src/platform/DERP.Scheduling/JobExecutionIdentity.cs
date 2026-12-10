using System.Collections.Frozen;
using DERP.Abstractions;
using DERP.Abstractions.Scheduling;
using Microsoft.Extensions.Configuration;

namespace DERP.Scheduling;

public sealed record JobWorkerOptions
{
    public string ActorId { get; init; } = "scheduler-system";
    public IReadOnlyList<string> AllowedOperations { get; init; } = [];
    public TimeSpan ShutdownTimeout { get; init; } = TimeSpan.FromSeconds(30);
    public static JobWorkerOptions Read(IConfiguration configuration)
    {
        var grants = configuration.GetSection("Scheduling:Worker:AllowedOperations").Get<string[]>() ?? [];
        var actor = configuration["Scheduling:Worker:ActorId"] ?? "scheduler-system";
        if (string.IsNullOrWhiteSpace(actor) || actor.Length > 200 || actor.Any(char.IsControl)
            || grants.Length > 32 || grants.Any(g => string.IsNullOrWhiteSpace(g) || g.Length > 200 || g.Any(char.IsControl) || g.Contains('*')))
            throw new ArgumentException("Invalid scheduler service identity or explicit operation grants.");
        return new() { ActorId = actor, AllowedOperations = Array.AsReadOnly(grants) };
    }
}

/// <summary>Execution principal, independent of the submitting user's audit label. No default grants.</summary>
public sealed class JobWorkerPrincipal(JobWorkerOptions options) : ICurrentActor, IOperationAuthorizer
{
    private readonly FrozenSet<string> grants = options.AllowedOperations.ToFrozenSet(StringComparer.Ordinal);
    public string ActorId => options.ActorId;
    public Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken cancellationToken = default) =>
        Task.FromResult(grants.Contains(operation));
}

/// <summary>Set by infrastructure before resolving scoped business services. Never set from persisted executable types.</summary>
public sealed class JobExecutionIdentity
{
    public JobWorkerPrincipal? Principal { get; private set; }
    public Guid? CompanyId { get; private set; }
    public Guid? ExecutionId { get; private set; }
    internal void Establish(JobWorkerPrincipal principal, JobExecutionContext context)
    {
        if (Principal is not null || context.ExecutionId == Guid.Empty)
            throw new InvalidOperationException("A job execution scope is established exactly once.");
        Principal = principal;
        CompanyId = context.CompanyId;
        ExecutionId = context.ExecutionId;
    }
}
