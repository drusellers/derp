using DERP.Abstractions.Scheduling;

namespace DERP.ApplicationComposition;

/// <summary>Optional company is explicit; a supplied company must match persisted local database ownership.</summary>
public sealed class LocalJobCompanyBinding(LocalFinancialCompanyBinding database) : IJobCompanyBinding
{
    public async Task RequireCompatible(Guid? companyId, CancellationToken cancellationToken)
    {
        if (companyId is null) return; // Explicitly global; never infer an ambient browser company.
        if (companyId == Guid.Empty || await database.GetCompanyId(cancellationToken) != companyId)
            throw new UnauthorizedAccessException("The job company must match the persisted database company binding.");
    }
}
