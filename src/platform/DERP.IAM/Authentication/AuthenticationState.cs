namespace DERP.IAM;

public enum EngineAuthenticationState { SetupRequired, Ready, LegacyConflict }
public interface IEngineAuthenticationState
{
    Task<EngineAuthenticationState> State(CancellationToken ct = default);
}
public sealed class AuthenticationBootstrap
{
    public int Id { get; set; } = 1;
    public Guid UserId { get; set; }
    public DateTimeOffset InitializedAt { get; set; }
}
public sealed class AuthenticationSession
{
    public string ReferenceHash { get; set; } = "";
    public Guid UserId { get; set; }
    public Guid IdentityId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset LastActivityAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
}
public sealed record AuthenticatedPerson(Guid UserId, string UserName, string DisplayName);
public sealed record LoginSession(string Reference, AuthenticatedPerson Person);
