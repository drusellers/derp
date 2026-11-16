using DERP.Abstractions.Onboarding;
using DERP.GL;

namespace DERP.Web.Onboarding;

/// <summary>GL owns periods and authorizes their reads; onboarding retains point-in-time evidence only.</summary>
public sealed class GlAccountingPeriodReferences(LocalCompanyBinding binding, GlPeriodOperations periods) : IOnboardingReferenceValidator
{
    public string ModuleId => "GL";
    public string Kind => "accounting-period";
    public async Task<OnboardingReference> Validate(Guid companyId, OnboardingReference reference, CancellationToken ct = default)
    {
        await binding.Require(companyId, ct);
        var period = (await periods.Detail(reference.Id, ct)).Period;
        // Closed periods are configured too. This evidence is not a claim that the month is open for posting.
        return new(ModuleId, Kind, period.Id, period.Label + " · " + period.Status, period.Version);
    }
}
