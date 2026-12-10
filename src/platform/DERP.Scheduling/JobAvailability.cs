using DERP.Abstractions;
using DERP.Abstractions.Scheduling;
using Microsoft.Extensions.Configuration;

namespace DERP.Scheduling;

/// <summary>Small job availability boundary, not presentation flags or a general feature platform.</summary>
public sealed class JobAvailability(JobRegistry registry, IConfiguration configuration, IJobCompanyBinding companies)
{
    public bool IsFeatureEnabled(string key) => registry.Definitions.Any(d => d.RequiredFeatures.Contains(key, StringComparer.Ordinal))
        && bool.TryParse(configuration["Scheduling:Features:" + key], out var enabled) && enabled;

    public async Task Require(JobDefinition definition, Guid? company, IOperationAuthorizer principal, bool execution,
        CancellationToken ct)
    {
        if (company == Guid.Empty || company is null && !definition.AllowsGlobalExecution)
            throw new ArgumentException("This job requires an explicitly bound company.");
        foreach (var feature in definition.RequiredFeatures)
            if (!IsFeatureEnabled(feature)) throw new InvalidOperationException("A required job feature is not enabled.");
        await companies.RequireCompatible(company, ct);
        if (execution && !await principal.IsAllowed("scheduling.workers.run", company ?? Guid.Empty, ct))
            throw new UnauthorizedAccessException("Scheduler service execution is not granted.");
        foreach (var operation in definition.RequiredOperations)
            if (!await principal.IsAllowed(operation, company ?? Guid.Empty, ct))
                throw new UnauthorizedAccessException("A required job operation is not granted.");
    }
}
