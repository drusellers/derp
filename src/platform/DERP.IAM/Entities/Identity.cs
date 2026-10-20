using DERP.Data;

namespace DERP.IAM;

/// <summary>
/// An authentication method for a DERP user.
/// Local identities are stored now; external providers such as Entra ID can be added later by provider/subject.
/// </summary>
public sealed class Identity : SoftDeletableEntity<Guid>
{
    public Guid UserId { get; set; }

    public User User { get; set; } = null!;

    public string Provider { get; set; } = string.Empty;

    public string Subject { get; set; } = string.Empty;

    public string? Email { get; set; }

    public string? NormalizedEmail { get; set; }

    public bool IsActive { get; set; } = true;

    public string? PasswordHash { get; set; }

    public string? PasswordHashAlgorithm { get; set; }

    public DateTimeOffset? LastAuthenticatedAt { get; set; }
}
