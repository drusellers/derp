using DERP.Abstractions.Onboarding;

namespace DERP.Web.Onboarding;

/// <summary>Local dev/test company restriction, not authenticated production IAM.</summary>
public sealed class LocalOnboardingAuthorizer(LocalCompanyBinding binding) : IOnboardingCompanyAuthorizer
{
    public Task<bool> IsAllowed(Guid companyId, string operation, string? moduleId, CancellationToken ct = default) =>
        binding.Allows(companyId, false, ct);
}
