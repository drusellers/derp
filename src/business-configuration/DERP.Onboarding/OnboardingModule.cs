using DERP.Abstractions.Modules;

namespace DERP.ModuleDeclarations;

public sealed class OnboardingModule : IModule
{
    public ModuleDefinition Definition { get; } = new("onboarding", "DERP.Onboarding", "Onboarding",
        "Company-scoped discovery and setup progress with persistent definitions, history and command receipts.", "business-configuration")
    {
        Projections = OnboardingProjections.All,
        Resources = OnboardingResources.All,
        PublicSurfaceReviewed = true,
        Operations = OnboardingPublicSurface.Operations,
        Permissions = OnboardingPublicSurface.Permissions,
        Dependencies = ["DERP.Data"]
    };
}
