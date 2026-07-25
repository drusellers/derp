using Microsoft.EntityFrameworkCore;

namespace DERP.IAM;

public sealed class LocalIdentityStore : ILocalIdentityStore
{
    private readonly IamDbContext context;

    public LocalIdentityStore(IamDbContext context)
    {
        this.context = context;
    }

    public async Task<User> CreateUserAsync(CreateLocalUserRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var userName = RequireValue(request.UserName, nameof(request.UserName));
        var displayName = RequireValue(request.DisplayName, nameof(request.DisplayName));
        var passwordHash = RequireValue(request.PasswordHash, nameof(request.PasswordHash));
        var email = string.IsNullOrWhiteSpace(request.Email) ? null : request.Email.Trim();
        var passwordHashAlgorithm = RequireValue(request.PasswordHashAlgorithm, nameof(request.PasswordHashAlgorithm));

        var user = new User
        {
            Id = Guid.NewGuid(),
            UserName = userName,
            NormalizedUserName = Normalize(userName),
            DisplayName = displayName,
            Email = email,
            NormalizedEmail = NormalizeNullable(email),
        };

        user.Identities.Add(new Identity
        {
            Id = Guid.NewGuid(),
            User = user,
            Provider = IdentityProviders.Local,
            Subject = Normalize(userName),
            Email = email,
            NormalizedEmail = NormalizeNullable(email),
            PasswordHash = passwordHash,
            PasswordHashAlgorithm = passwordHashAlgorithm,
        });

        context.Users.Add(user);
        await context.SaveChangesAsync(cancellationToken);

        return user;
    }

    public Task<Identity?> FindIdentityAsync(string subject, CancellationToken cancellationToken = default)
    {
        var normalizedSubject = Normalize(RequireValue(subject, nameof(subject)));

        return context.Identities
            .Include(identity => identity.User)
            .SingleOrDefaultAsync(
                identity => identity.Provider == IdentityProviders.Local &&
                    identity.Subject == normalizedSubject &&
                    identity.IsActive &&
                    identity.User.IsActive,
                cancellationToken);
    }

    private static string RequireValue(string value, string parameterName)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ArgumentException($"{parameterName} is required.", parameterName);
        }

        return value.Trim();
    }

    private static string Normalize(string value) => value.Trim().ToUpperInvariant();

    private static string? NormalizeNullable(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : Normalize(value);
}
