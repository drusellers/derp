using DERP.Data;

namespace DERP.IAM;

/// <summary>
/// A person who can act in DERP.
/// Authentication details are stored separately as identities.
/// </summary>
public sealed class User : SoftDeletableEntity<Guid>
{
    public string UserName { get; set; } = string.Empty;

    public string NormalizedUserName { get; set; } = string.Empty;

    public string DisplayName { get; set; } = string.Empty;

    public string? Email { get; set; }

    public string? NormalizedEmail { get; set; }

    public bool IsActive { get; set; } = true;

    public ICollection<Identity> Identities { get; } = new List<Identity>();
}
