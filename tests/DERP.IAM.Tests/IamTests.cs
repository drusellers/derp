using DERP.Data;
using DERP.IAM;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace DERP.IAM.Tests;

public sealed class IamModelTests
{
    [Test]
    public void Iam_context_maps_users_and_identities_to_the_IAM_schema()
    {
        using var context = CreateContext();

        var userEntity = context.Model.FindEntityType(typeof(User));
        var identityEntity = context.Model.FindEntityType(typeof(Identity));

        Assert.That(userEntity, Is.Not.Null);
        Assert.That(identityEntity, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(userEntity!.GetSchema(), Is.EqualTo(IamDataDefaults.Schema));
            Assert.That(userEntity.GetTableName(), Is.EqualTo("users"));
            Assert.That(userEntity.FindProperty(nameof(User.UserName))!.GetColumnName(), Is.EqualTo("user_name"));
            Assert.That(userEntity.FindProperty(nameof(User.NormalizedUserName))!.GetMaxLength(), Is.EqualTo(IamDataDefaults.UserNameMaxLength));
            Assert.That(userEntity.FindProperty(nameof(User.Version))!.IsConcurrencyToken, Is.True);
            Assert.That(userEntity.GetDeclaredQueryFilters().Any(filter => filter.Key == "DerpSoftDelete"), Is.True);

            Assert.That(identityEntity!.GetSchema(), Is.EqualTo(IamDataDefaults.Schema));
            Assert.That(identityEntity.GetTableName(), Is.EqualTo("identities"));
            Assert.That(identityEntity.FindProperty(nameof(Identity.Provider))!.GetColumnName(), Is.EqualTo("provider"));
            Assert.That(identityEntity.FindProperty(nameof(Identity.Provider))!.GetMaxLength(), Is.EqualTo(IamDataDefaults.IdentityProviderMaxLength));
            Assert.That(identityEntity.GetIndexes().Any(index => index.GetDatabaseName() == "ux_identities_provider_subject"), Is.True);
        });
    }

    private static IamDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<IamDbContext>()
            .UseDerpDatabase(new DerpDataOptions
            {
                ConnectionString = IamTestConnectionStrings.Default,
                EnableRetryOnFailure = false,
            })
            .Options;

        return new IamDbContext(options);
    }
}

[TestFixture]
[NonParallelizable]
public sealed class IamPostgresIntegrationTests
{
    [OneTimeSetUp]
    public async Task RequirePostgres()
    {
        var adminConnectionString = new NpgsqlConnectionStringBuilder(IamTestConnectionStrings.Default)
        {
            Database = "postgres",
        }.ConnectionString;

        var deadline = DateTimeOffset.UtcNow.AddSeconds(30);
        Exception? lastException = null;

        while (DateTimeOffset.UtcNow < deadline)
        {
            try
            {
                await using var connection = new NpgsqlConnection(adminConnectionString);
                await connection.OpenAsync();
                return;
            }
            catch (Exception exception) when (exception is NpgsqlException or TimeoutException or InvalidOperationException)
            {
                lastException = exception;
                await Task.Delay(TimeSpan.FromSeconds(1));
            }
        }

        Assert.Fail($"PostgreSQL is not available. Start it with `docker compose up -d postgres`. Last error: {lastException?.Message}");
    }

    [SetUp]
    public async Task RecreateDatabase()
    {
        await using var services = BuildServices();
        await using var scope = services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<IamDbContext>();

        await context.Database.EnsureDeletedAsync();
        await context.Database.EnsureCreatedAsync();
    }

    [Test]
    public async Task EnsureCreated_creates_the_IAM_schema()
    {
        await using var connection = new NpgsqlConnection(IamTestConnectionStrings.Default);
        await connection.OpenAsync();

        await using var command = connection.CreateCommand();
        command.CommandText = "select exists(select 1 from information_schema.schemata where schema_name = 'IAM')";

        var schemaExists = (bool)(await command.ExecuteScalarAsync())!;

        Assert.That(schemaExists, Is.True);
    }

    [Test]
    public async Task Local_identity_store_creates_user_and_local_identity()
    {
        await using var services = BuildServices();
        await using var scope = services.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<ILocalIdentityStore>();

        var user = await store.CreateUserAsync(new CreateLocalUserRequest(
            "alice",
            "Alice Example",
            "hash:already-hashed",
            "alice@example.com",
            "test-hasher"));

        var identity = await store.FindIdentityAsync("ALICE");

        Assert.Multiple(() =>
        {
            Assert.That(user.Id, Is.Not.EqualTo(Guid.Empty));
            Assert.That(user.UserName, Is.EqualTo("alice"));
            Assert.That(user.NormalizedUserName, Is.EqualTo("ALICE"));
            Assert.That(identity, Is.Not.Null);
            Assert.That(identity!.Provider, Is.EqualTo(IdentityProviders.Local));
            Assert.That(identity.Subject, Is.EqualTo("ALICE"));
            Assert.That(identity.PasswordHash, Is.EqualTo("hash:already-hashed"));
            Assert.That(identity.PasswordHashAlgorithm, Is.EqualTo("test-hasher"));
            Assert.That(identity.User.DisplayName, Is.EqualTo("Alice Example"));
        });
    }

    private static ServiceProvider BuildServices()
    {
        var services = new ServiceCollection();

        services.AddDerpIam(options =>
        {
            options.ConnectionString = IamTestConnectionStrings.Default;
            options.EnableRetryOnFailure = false;
        });

        return services.BuildServiceProvider(validateScopes: true);
    }
}

internal static class IamTestConnectionStrings
{
    private const string ComposeDefault = "Host=localhost;Port=54329;Database=derp_iam_test;Username=derp;Password=derp;Include Error Detail=true";

    public static string Default =>
        Environment.GetEnvironmentVariable("DERP_IAM_TEST_POSTGRES_CONNECTION_STRING") ?? ComposeDefault;
}
