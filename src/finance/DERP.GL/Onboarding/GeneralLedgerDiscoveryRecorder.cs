using System.Text.Json;
using DERP.Abstractions.Onboarding;

namespace DERP.GL;

/// <summary>Example module contribution through the shared application boundary, never onboarding tables.</summary>
public sealed class GeneralLedgerDiscoveryRecorder(IOnboardingService onboarding)
{
    public Task<OnboardingResult> Record(Guid companyId, Guid onboardingId, Guid commandId, Guid expectedVersion,
        string text, string targetModule = "GL", CancellationToken ct = default) =>
        onboarding.Record(companyId, onboardingId, new(commandId, expectedVersion, targetModule, null,
            OnboardingEntryType.Note, JsonSerializer.SerializeToElement(text), OnboardingStage.Discovery,
            SourceModuleId: "GL"), ct);
}
