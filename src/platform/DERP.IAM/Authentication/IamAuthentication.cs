using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DERP.IAM;

/// <summary>Transport-neutral local authentication. Every call owns fresh state; no HTTP or host dependencies.</summary>
public sealed class IamAuthentication(NpgsqlDataSource source, TimeProvider clock) : IEngineAuthenticationState
{
    public const string Algorithm = "AspNetCore.Identity.V3";
    private static readonly PasswordHasher<User> Hasher = new();
    private static readonly User DummyUser = new();
    private static readonly string DummyHash = Hasher.HashPassword(DummyUser, Convert.ToHexString(RandomNumberGenerator.GetBytes(32)));
    private const long BootstrapLock = 0x4445525049414D;

    private static IamDbContext Context(NpgsqlConnection connection) =>
        new(new DbContextOptionsBuilder<IamDbContext>().UseNpgsql(connection).Options);

    public async Task<EngineAuthenticationState> State(CancellationToken ct = default)
    {
        await using var connection = await source.OpenConnectionAsync(ct);
        // One statement snapshot: never transiently interpret committed setup as legacy state.
        await using var command = new NpgsqlCommand("""
            SELECT CASE WHEN EXISTS(SELECT 1 FROM "IAM".authentication_bootstrap) THEN 1
            WHEN EXISTS(SELECT 1 FROM "IAM".users) OR EXISTS(SELECT 1 FROM "IAM".identities) THEN 2 ELSE 0 END
            """, connection);
        return (EngineAuthenticationState)(int)(await command.ExecuteScalarAsync(ct))!;
    }

    public async Task Bootstrap(string password, string confirmation, CancellationToken ct = default)
    {
        if (password is null || password.Length is < 15 or > 128 || password != confirmation)
            throw new ArgumentException("Supply matching passwords of 15–128 characters.");
        await using var connection = await source.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await using var db = Context(connection);
        await db.Database.UseTransactionAsync(transaction, ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({BootstrapLock})", ct);
        await db.Database.ExecuteSqlRawAsync("""LOCK TABLE "IAM".users, "IAM".identities IN SHARE ROW EXCLUSIVE MODE""", ct);
        if (await db.Set<AuthenticationBootstrap>().AnyAsync(ct))
            throw new InvalidOperationException("Engine setup has already completed.");
        if (await db.Users.IgnoreQueryFilters().AnyAsync(ct) || await db.Identities.IgnoreQueryFilters().AnyAsync(ct))
            throw new InvalidOperationException("Existing IAM history requires operator review; setup cannot adopt or reset accounts.");
        var now = clock.GetUtcNow();
        var user = new User { Id = Guid.NewGuid(), UserName = "sa", NormalizedUserName = "SA", DisplayName = "System administrator",
            CreatedAt = now, CreatedBy = "iam-bootstrap" };
        user.Identities.Add(new Identity { Id = Guid.NewGuid(), User = user, Provider = IdentityProviders.Local, Subject = "SA",
            PasswordHash = Hasher.HashPassword(user, password), PasswordHashAlgorithm = Algorithm, CreatedAt = now, CreatedBy = "iam-bootstrap" });
        db.Users.Add(user);
        db.Add(new AuthenticationBootstrap { UserId = user.Id, InitializedAt = now });
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    public async Task<LoginSession?> Login(string? username, string? password, CancellationToken ct = default)
    {
        if (username is null || username.Length > 256 || password is null || password.Length > 128)
        {
            Hasher.VerifyHashedPassword(DummyUser, DummyHash, "");
            return null;
        }
        await using var connection = await source.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await using var db = Context(connection);
        await db.Database.UseTransactionAsync(transaction, ct);
        if (!await db.Set<AuthenticationBootstrap>().AnyAsync(ct)) return null;
        var subject = username.Trim().ToUpperInvariant();
        var identity = await db.Identities.FromSqlInterpolated($"""
            SELECT * FROM "IAM".identities WHERE provider = {IdentityProviders.Local} AND subject = {subject}
            AND NOT is_deleted FOR UPDATE
            """).Include(i => i.User).SingleOrDefaultAsync(i => i.IsActive && i.User.IsActive, ct);
        var supported = identity?.PasswordHashAlgorithm == Algorithm && identity.PasswordHash is not null;
        PasswordVerificationResult verified;
        try { verified = Hasher.VerifyHashedPassword(supported ? identity!.User : DummyUser,
            supported ? identity!.PasswordHash! : DummyHash, password); }
        catch (Exception ex) when (ex is FormatException or ArgumentException) { verified = PasswordVerificationResult.Failed; }
        if (!supported || verified == PasswordVerificationResult.Failed) return null;
        if (verified == PasswordVerificationResult.SuccessRehashNeeded)
            identity!.PasswordHash = Hasher.HashPassword(identity.User, password);
        var now = clock.GetUtcNow();
        identity!.LastAuthenticatedAt = now;
        identity.Version = Guid.NewGuid();
        identity.ModifiedAt = now;
        identity.ModifiedBy = identity.UserId.ToString("D");
        var reference = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        db.Add(new AuthenticationSession { ReferenceHash = Hash(reference), UserId = identity.UserId, IdentityId = identity.Id,
            CreatedAt = now, LastActivityAt = now, ExpiresAt = now.AddHours(8) });
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return new LoginSession(reference, new(identity.UserId, identity.User.UserName, identity.User.DisplayName));
    }

    public async Task<AuthenticatedPerson?> Validate(string reference, CancellationToken ct = default)
    {
        if (reference.Length != 64 || reference.Any(c => !Uri.IsHexDigit(c))) return null;
        await using var connection = await source.OpenConnectionAsync(ct);
        await using var command = new NpgsqlCommand("""
            UPDATE "IAM".authentication_sessions AS s
            SET last_activity_at = GREATEST(s.last_activity_at, @now)
            FROM "IAM".identities AS i, "IAM".users AS u
            WHERE s.reference_hash = @hash AND s.revoked_at IS NULL
              AND s.created_at <= @now AND s.expires_at > @now AND s.last_activity_at > @idle
              AND i.id = s.identity_id AND i.user_id = s.user_id AND u.id = s.user_id
              AND i.provider = 'local' AND i.password_hash_algorithm = @algorithm AND i.password_hash IS NOT NULL AND i.password_hash <> ''
              AND i.is_active AND NOT i.is_deleted AND u.is_active AND NOT u.is_deleted
            RETURNING u.id, u.user_name, u.display_name
            """, connection);
        var now = clock.GetUtcNow();
        command.Parameters.AddWithValue("now", now);
        command.Parameters.AddWithValue("idle", now.AddMinutes(-30));
        command.Parameters.AddWithValue("hash", Hash(reference));
        command.Parameters.AddWithValue("algorithm", Algorithm);
        await using var reader = await command.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct) ? new(reader.GetGuid(0), reader.GetString(1), reader.GetString(2)) : null;
    }

    public async Task Revoke(string reference, CancellationToken ct = default)
    {
        await using var connection = await source.OpenConnectionAsync(ct);
        await using var command = new NpgsqlCommand("""
            UPDATE "IAM".authentication_sessions SET revoked_at = COALESCE(revoked_at, @now) WHERE reference_hash = @hash
            """, connection);
        command.Parameters.AddWithValue("now", clock.GetUtcNow());
        command.Parameters.AddWithValue("hash", Hash(reference));
        await command.ExecuteNonQueryAsync(ct);
    }
    private static string Hash(string reference) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(reference)));
}
