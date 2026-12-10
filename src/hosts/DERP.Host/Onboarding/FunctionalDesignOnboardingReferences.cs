using DERP.Abstractions.Onboarding;
using DERP.FunctionalDesign;

namespace DERP.Web.Onboarding;

public sealed class FunctionalDesignOnboardingReferences(LocalCompanyBinding binding, FunctionalDesignOperations design) : IOnboardingReferenceValidator
{
    public string ModuleId => "FDD";
    public string Kind => "interview";
    public async Task<OnboardingReference> Validate(Guid companyId, OnboardingReference reference, CancellationToken ct = default)
    {
        await binding.Require(companyId, ct);
        var detail = await design.Detail(reference.Id, ct);
        return new(ModuleId, Kind, reference.Id, detail.Session.Name, detail.Session.Version);
    }
}

public sealed class FunctionalDesignReceiptReferences(LocalCompanyBinding binding, FunctionalDesignOperations design) : IOnboardingReferenceValidator
{
    public string ModuleId => "FDD";
    public string Kind => "receipt";
    public async Task<OnboardingReference> Validate(Guid companyId, OnboardingReference reference, CancellationToken ct = default)
    {
        await binding.Require(companyId, ct);
        var receipt = await design.Receipt(reference.Id, ct);
        if (receipt.Operation != "ApplyDesign") throw new ArgumentException("Choose an FDD application receipt.");
        return new(ModuleId, Kind, reference.Id, "FDD application receipt", receipt.Version);
    }
}
