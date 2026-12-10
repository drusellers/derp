using DERP.IAM;
using DERP.Migrations;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DERP.IAM.Tests;

[NonParallelizable]
public sealed class AuthenticationTests
{
    private string connectionString = null!;
    private NpgsqlDataSource source = null!;
    private readonly Clock clock = new();
    private const string Password = "  correct horse battery staple  ";
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }
    private IamAuthentication Auth => new(source, clock);
    private IamDbContext Db() => new(ModuleContexts.Options<IamDbContext>("IAM", connectionString));
    [SetUp]
    public async Task Setup()
    {
        var builder = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("DERP_IAM_TEST_POSTGRES_CONNECTION_STRING")
            ?? ModuleContexts.DesignTimeConnection) { Database = "derp_auth_" + Guid.NewGuid().ToString("N") };
        connectionString = builder.ConnectionString;
        source = NpgsqlDataSource.Create(connectionString);
        clock.Now = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
        await using var db = Db();
        await db.Database.MigrateAsync();
    }
    [TearDown]
    public async Task Cleanup()
    {
        await source.DisposeAsync();
        await using var db = Db();
        await db.Database.EnsureDeletedAsync(); // Uniquely named disposable database only.
    }

    [Test]
    public async Task Bootstrap_is_atomic_once_and_never_reopens_after_deleted_identity()
    {
        Assert.That(await Auth.State(), Is.EqualTo(EngineAuthenticationState.SetupRequired));
        async Task<bool> Attempt()
        {
            try { await Auth.Bootstrap(Password, Password); return true; }
            catch (InvalidOperationException) { return false; }
        }
        Assert.That((await Task.WhenAll(Attempt(), Attempt())).Count(x => x), Is.EqualTo(1));
        Assert.That(await Auth.State(), Is.EqualTo(EngineAuthenticationState.Ready));
        await using var db = Db();
        var user = await db.Users.SingleAsync();
        var identity = await db.Identities.SingleAsync();
        Assert.That(user.UserName, Is.EqualTo("sa"));
        Assert.That(identity.PasswordHash, Does.Not.Contain(Password));
        Assert.That(await Auth.Login("sa", Password.Trim()), Is.Null);
        identity.IsDeleted = true;
        user.IsDeleted = true;
        await db.SaveChangesAsync();
        Assert.That(await Auth.State(), Is.EqualTo(EngineAuthenticationState.Ready));
        Assert.ThrowsAsync<InvalidOperationException>(() => Auth.Bootstrap(Password, Password));
        Assert.ThrowsAsync<PostgresException>(async () =>
            await db.Database.ExecuteSqlRawAsync("""DELETE FROM "IAM".authentication_bootstrap"""));
    }

    [Test]
    public async Task Sessions_rotate_store_only_hashes_revoke_and_expire_at_both_boundaries()
    {
        await Auth.Bootstrap(Password, Password);
        Assert.That(await Auth.Login("unknown", Password), Is.Null);
        var first = (await Auth.Login("SA", Password))!;
        var second = (await Auth.Login("sa", Password))!;
        Assert.That(first.Reference, Is.Not.EqualTo(second.Reference));
        await using var db = Db();
        Assert.That(await db.Set<AuthenticationSession>().AnyAsync(s => s.ReferenceHash == first.Reference), Is.False);
        Assert.That(await Auth.Validate(first.Reference), Is.Not.Null);
        await Auth.Revoke(first.Reference);
        Assert.That(await Auth.Validate(first.Reference), Is.Null);
        clock.Now = clock.Now.AddMinutes(30);
        Assert.That(await Auth.Validate(second.Reference), Is.Null, "Idle boundary is exclusive.");
        var absolute = (await Auth.Login("sa", Password))!;
        for (var i = 0; i < 16; i++)
        {
            clock.Now = clock.Now.AddMinutes(29);
            Assert.That(await Auth.Validate(absolute.Reference), Is.Not.Null);
        }
        clock.Now = clock.Now.AddMinutes(16); // Exactly 8 hours after creation despite activity.
        Assert.That(await Auth.Validate(absolute.Reference), Is.Null);
    }

    [TestCase("user")]
    [TestCase("identity")]
    [TestCase("algorithm")]
    [TestCase("missing-hash")]
    public async Task Every_session_request_rechecks_active_identity_and_supported_algorithm(string change)
    {
        await Auth.Bootstrap(Password, Password);
        var session = (await Auth.Login("sa", Password))!;
        await using var db = Db();
        var identity = await db.Identities.Include(i => i.User).SingleAsync();
        if (change == "user") identity.User.IsActive = false;
        if (change == "identity") identity.IsActive = false;
        if (change == "algorithm") identity.PasswordHashAlgorithm = "unknown";
        if (change == "missing-hash") identity.PasswordHash = null;
        await db.SaveChangesAsync();
        Assert.That(await Auth.Validate(session.Reference), Is.Null);
        Assert.That(await Auth.Login("sa", Password), Is.Null);
    }

    [Test]
    public async Task Framework_rehash_and_concurrent_login_preserve_valid_sessions()
    {
        await Auth.Bootstrap(Password, Password);
        await using var db = Db();
        var identity = await db.Identities.Include(i => i.User).SingleAsync();
        var oldHasher = new Microsoft.AspNetCore.Identity.PasswordHasher<User>(
            Microsoft.Extensions.Options.Options.Create(new Microsoft.AspNetCore.Identity.PasswordHasherOptions { IterationCount = 10000 }));
        identity.PasswordHash = oldHasher.HashPassword(identity.User, Password);
        var oldHash = identity.PasswordHash;
        await db.SaveChangesAsync();
        var sessions = await Task.WhenAll(Auth.Login("sa", Password), Auth.Login("sa", Password));
        Assert.That(sessions.All(s => s is not null), Is.True);
        foreach (var session in sessions) Assert.That(await Auth.Validate(session!.Reference), Is.Not.Null);
        db.ChangeTracker.Clear();
        Assert.That((await db.Identities.SingleAsync()).PasswordHash, Is.Not.EqualTo(oldHash));
    }

    [Test]
    public async Task Legacy_state_is_not_adopted_and_password_policy_does_not_commit_partial_setup()
    {
        Assert.ThrowsAsync<ArgumentException>(() => Auth.Bootstrap("short", "short"));
        Assert.ThrowsAsync<ArgumentException>(() => Auth.Bootstrap(Password, Password + "x"));
        Assert.ThrowsAsync<ArgumentException>(() => Auth.Bootstrap(new string('x', 129), new string('x', 129)));
        Assert.That(await Auth.State(), Is.EqualTo(EngineAuthenticationState.SetupRequired));
        await using var db = Db();
        await new LocalIdentityStore(db).CreateUserAsync(new("legacy", "Legacy", "opaque", null, "unknown"));
        Assert.That(await Auth.State(), Is.EqualTo(EngineAuthenticationState.LegacyConflict));
        Assert.ThrowsAsync<InvalidOperationException>(() => Auth.Bootstrap(Password, Password));
    }

    [Test]
    public async Task Bootstrap_rolls_back_user_and_identity_if_completion_insert_fails()
    {
        await using var db = Db();
        await db.Database.ExecuteSqlRawAsync("""
            CREATE FUNCTION "IAM".reject_bootstrap() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN RAISE EXCEPTION 'test rollback'; END $$;
            CREATE TRIGGER reject_bootstrap BEFORE INSERT ON "IAM".authentication_bootstrap
            FOR EACH ROW EXECUTE FUNCTION "IAM".reject_bootstrap();
            """);
        Assert.ThrowsAsync<DbUpdateException>(() => Auth.Bootstrap(Password, Password));
        Assert.That(await db.Users.IgnoreQueryFilters().CountAsync(), Is.Zero);
        Assert.That(await db.Identities.IgnoreQueryFilters().CountAsync(), Is.Zero);
        Assert.That(await Auth.State(), Is.EqualTo(EngineAuthenticationState.SetupRequired));
    }
}
