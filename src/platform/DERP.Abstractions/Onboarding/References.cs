namespace DERP.Abstractions.Onboarding;

public sealed record OnboardingReferenceType(string ModuleId, string Kind);
public sealed record OnboardingReference(string ModuleId, string Kind, Guid Id, string? Label = null, Guid? Version = null);
public interface IOnboardingReferenceValidator
{
    string ModuleId { get; }
    string Kind { get; }
    /// <summary>Prove company ownership and read permission; return trusted labels/version, or throw.</summary>
    Task<OnboardingReference> Validate(Guid companyId, OnboardingReference reference, CancellationToken ct = default);
}
