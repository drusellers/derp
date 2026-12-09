using DERP.Abstractions.Resources;

namespace DERP.ModuleDeclarations;

public static class OnboardingProjections
{
    public static IReadOnlyList<ResourceProjectionDefinition> All { get; } = Array.AsReadOnly<ResourceProjectionDefinition>(
    [
        new ResourceProjectionDefinition("onboarding.preview", "Onboarding progress and previews", ["onboarding.progress", "onboarding.definitions"], "Verification history does not prove perpetual production readiness.") { Owner = "DERP.Onboarding" },
    ]);
}
