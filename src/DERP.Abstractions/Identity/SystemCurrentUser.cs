namespace DERP.Abstractions;

/// <summary>
/// Default non-person actor used for background work, bootstrap code, and unauthenticated infrastructure.
/// </summary>
public sealed class SystemCurrentUser : ICurrentUser
{
    public static SystemCurrentUser Instance { get; } = new();

    private SystemCurrentUser()
    {
    }

    public string ActorId => "system";

    public Guid? UserId => null;

    public string? UserName => null;

    public string DisplayName => "System";

    public bool IsAuthenticated => false;
}
