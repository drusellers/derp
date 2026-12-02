namespace DERP.Abstractions.Onboarding;

/// <summary>Authenticated company access supplied by the host, never inferred from an audit label.</summary>
public interface IOnboardingCompanyAuthorizer
{
    Task<bool> IsAllowed(Guid companyId, string operation, string? moduleId, CancellationToken ct = default);
}

/// <summary>Optional local-host database binding, checked inside each command transaction.</summary>
public interface IOnboardingDatabaseBinding
{
    /// <summary>Optional explicit restriction; empty requires an existing persisted database binding.</summary>
    Guid CompanyId { get; }
}
