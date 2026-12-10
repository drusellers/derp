using DERP.Abstractions;
using DERP.Abstractions.Onboarding;
using DERP.GL;

namespace DERP.Web.Onboarding;

public sealed class GlOnboardingReferences(LocalCompanyBinding binding, GlReports gl, IOperationAuthorizer authorizer) : IOnboardingReferenceValidator
{
    public string ModuleId => "GL";
    public string Kind => "account";
    public async Task<OnboardingReference> Validate(Guid companyId, OnboardingReference reference, CancellationToken ct = default)
    {
        await binding.Require(companyId, ct);
        if (!await authorizer.IsAllowed("ReadAccount", reference.Id, ct)) throw new UnauthorizedAccessException();
        var account = await gl.SetupReference(reference.Id, ct);
        if (!account.IsActive) throw new InvalidOperationException("Choose an active GL account.");
        return new(ModuleId, Kind, account.Id, account.Number + " · " + account.Name, account.Version);
    }
}
