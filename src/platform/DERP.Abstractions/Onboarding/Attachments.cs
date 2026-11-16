namespace DERP.Abstractions.Onboarding;

public sealed record OnboardingFile(string ObjectKey, string Filename, string ContentType, long? Size = null, string? Checksum = null);
public interface IOnboardingAttachmentStorage
{
    /// <summary>Attest that an externally stored object belongs to this company and entry. No upload side effects.</summary>
    Task<bool> Owns(Guid companyId, Guid entryId, OnboardingFile file, CancellationToken ct = default);
}
