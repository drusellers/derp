namespace DERP.IAM;

/// <summary>
/// Local IAM store for DERP-managed identities.
/// This is deliberately about persistence, not password hashing policy.
/// </summary>
public interface ILocalIdentityStore
{
    Task<User> CreateUserAsync(CreateLocalUserRequest request, CancellationToken cancellationToken = default);

    Task<Identity?> FindIdentityAsync(string subject, CancellationToken cancellationToken = default);
}
