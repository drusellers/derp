using DERP.Abstractions;
using DERP.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using Npgsql;

namespace DERP.Data.Tests;

public sealed class DerpDataOptionsTests
{
    [Test]
    public void Validate_requires_a_connection_string()
    {
        var options = new DerpDataOptions();

        var exception = Assert.Throws<InvalidOperationException>(options.Validate);

        Assert.That(exception!.Message, Does.Contain("connection string"));
    }

    [Test]
    public void Validate_rejects_non_positive_command_timeout()
    {
        var options = new DerpDataOptions
        {
            ConnectionString = TestConnectionStrings.Default,
            CommandTimeoutSeconds = 0,
        };

        var exception = Assert.Throws<InvalidOperationException>(options.Validate);

        Assert.That(exception!.Message, Does.Contain("CommandTimeoutSeconds"));
    }
}

public sealed class PostgresHealthCheckTests
{
    [Test]
    public async Task CheckHealthAsync_reports_unhealthy_when_connection_string_is_missing()
    {
        var healthCheck = new PostgresHealthCheck(Options.Create(new DerpDataOptions()));

        var result = await healthCheck.CheckHealthAsync(new HealthCheckContext());

        Assert.Multiple(() =>
        {
            Assert.That(result.Status, Is.EqualTo(HealthStatus.Unhealthy));
            Assert.That(result.Description, Does.Contain("ConnectionStrings:Derp"));
        });
    }
}

public sealed class DerpDataModelConventionTests
{
    [Test]
    public void UseDerpDatabase_configures_the_npgsql_provider()
    {
        using var context = CreateContext();

        Assert.That(context.Database.ProviderName, Is.EqualTo("Npgsql.EntityFrameworkCore.PostgreSQL"));
    }

    [Test]
    public void Model_conventions_configure_common_entity_shape()
    {
        using var context = CreateContext();
        var entityType = context.Model.FindEntityType(typeof(TestRecord));

        Assert.That(entityType, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(entityType!.GetSchema(), Is.EqualTo(TestDerpDbContext.Schema));
            Assert.That(entityType.FindProperty(nameof(TestRecord.Amount))!.GetPrecision(), Is.EqualTo(DerpDataDefaults.MoneyPrecision));
            Assert.That(entityType.FindProperty(nameof(TestRecord.Amount))!.GetScale(), Is.EqualTo(DerpDataDefaults.MoneyScale));
            Assert.That(entityType.FindProperty(nameof(TestRecord.CreatedBy))!.GetMaxLength(), Is.EqualTo(DerpDataDefaults.AuditActorMaxLength));
            Assert.That(entityType.FindProperty(nameof(TestRecord.ModifiedBy))!.GetMaxLength(), Is.EqualTo(DerpDataDefaults.AuditActorMaxLength));
            Assert.That(entityType.FindProperty(nameof(TestRecord.DeletedBy))!.GetMaxLength(), Is.EqualTo(DerpDataDefaults.AuditActorMaxLength));
            Assert.That(entityType.FindProperty(nameof(TestRecord.Version))!.IsConcurrencyToken, Is.True);
            Assert.That(entityType.GetDeclaredQueryFilters().Any(filter => filter.Key == "DerpSoftDelete"), Is.True);
        });
    }

    private static TestDerpDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<TestDerpDbContext>()
            .UseDerpDatabase(new DerpDataOptions
            {
                ConnectionString = TestConnectionStrings.Default,
                EnableRetryOnFailure = false,
            })
            .Options;

        return new TestDerpDbContext(options);
    }
}

[TestFixture]
[NonParallelizable]
public sealed class DerpDataPostgresIntegrationTests
{
    [OneTimeSetUp]
    public async Task RequirePostgres()
    {
        var adminConnectionString = new NpgsqlConnectionStringBuilder(TestConnectionStrings.Default)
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
        await using var services = BuildServices(new MutableTimeProvider(DateTimeOffset.UnixEpoch), "setup");
        await using var scope = services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<TestDerpDbContext>();

        await context.Database.EnsureDeletedAsync();
        await context.Database.EnsureCreatedAsync();
    }

    [Test]
    public async Task PostgresHealthCheck_reports_healthy_when_postgres_is_available()
    {
        var healthCheck = new PostgresHealthCheck(Options.Create(new DerpDataOptions
        {
            ConnectionString = TestConnectionStrings.Default,
        }));

        var result = await healthCheck.CheckHealthAsync(new HealthCheckContext());

        Assert.Multiple(() =>
        {
            Assert.That(result.Status, Is.EqualTo(HealthStatus.Healthy));
            Assert.That(result.Description, Does.Contain("PostgreSQL"));
        });
    }

    [Test]
    public async Task SaveChanges_applies_audit_concurrency_soft_delete_and_postgres_array_values()
    {
        var timeProvider = new MutableTimeProvider(new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero));
        await using var services = BuildServices(timeProvider, "alice");
        await using var scope = services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<TestDerpDbContext>();

        var record = new TestRecord
        {
            Id = Guid.NewGuid(),
            Name = "Original",
            Amount = 123.4567m,
            Tags = ["erp", "postgres"],
        };

        context.Records.Add(record);
        await context.SaveChangesAsync();

        var createdVersion = record.Version;
        Assert.Multiple(() =>
        {
            Assert.That(record.CreatedAt, Is.EqualTo(timeProvider.UtcNow));
            Assert.That(record.CreatedBy, Is.EqualTo("alice"));
            Assert.That(record.ModifiedAt, Is.Null);
            Assert.That(record.ModifiedBy, Is.Null);
            Assert.That(createdVersion, Is.Not.EqualTo(Guid.Empty));
        });

        timeProvider.UtcNow = new DateTimeOffset(2026, 1, 3, 3, 4, 5, TimeSpan.Zero);
        record.Name = "Updated";
        await context.SaveChangesAsync();

        var modifiedVersion = record.Version;
        Assert.Multiple(() =>
        {
            Assert.That(record.ModifiedAt, Is.EqualTo(timeProvider.UtcNow));
            Assert.That(record.ModifiedBy, Is.EqualTo("alice"));
            Assert.That(modifiedVersion, Is.Not.EqualTo(createdVersion));
        });

        context.ChangeTracker.Clear();
        var reloaded = await context.Records.SingleAsync();

        Assert.Multiple(() =>
        {
            Assert.That(reloaded.Amount, Is.EqualTo(123.4567m));
            Assert.That(reloaded.Tags, Is.EqualTo(new[] { "erp", "postgres" }));
            Assert.That(reloaded.CreatedBy, Is.EqualTo("alice"));
            Assert.That(reloaded.ModifiedBy, Is.EqualTo("alice"));
        });

        timeProvider.UtcNow = new DateTimeOffset(2026, 1, 4, 3, 4, 5, TimeSpan.Zero);
        context.Remove(reloaded);
        await context.SaveChangesAsync();

        Assert.Multiple(() =>
        {
            Assert.That(reloaded.IsDeleted, Is.True);
            Assert.That(reloaded.DeletedAt, Is.EqualTo(timeProvider.UtcNow));
            Assert.That(reloaded.DeletedBy, Is.EqualTo("alice"));
            Assert.That(reloaded.Version, Is.Not.EqualTo(modifiedVersion));
        });

        Assert.That(await context.Records.CountAsync(), Is.Zero);

        var softDeletedRecord = await context.Records.IgnoreQueryFilters().SingleAsync();
        Assert.Multiple(() =>
        {
            Assert.That(softDeletedRecord.IsDeleted, Is.True);
            Assert.That(softDeletedRecord.Tags, Is.EqualTo(new[] { "erp", "postgres" }));
        });
    }

    private static ServiceProvider BuildServices(MutableTimeProvider timeProvider, string actorId)
    {
        var services = new ServiceCollection();

        services.AddSingleton<TimeProvider>(timeProvider);
        services.AddScoped<ICurrentActor>(_ => new TestDataActor(actorId));
        services.AddDerpDbContext<TestDerpDbContext>(options =>
        {
            options.ConnectionString = TestConnectionStrings.Default;
            options.EnableRetryOnFailure = false;
        });

        return services.BuildServiceProvider(validateScopes: true);
    }
}

internal static class TestConnectionStrings
{
    private const string ComposeDefault = "Host=localhost;Port=54329;Database=derp_test;Username=derp;Password=derp;Include Error Detail=true";

    public static string Default =>
        Environment.GetEnvironmentVariable("DERP_TEST_POSTGRES_CONNECTION_STRING") ?? ComposeDefault;
}

public sealed class TestDerpDbContext(DbContextOptions<TestDerpDbContext> options) : DerpDbContext(options)
{
    internal const string Schema = "derp_data_tests";

    public DbSet<TestRecord> Records => Set<TestRecord>();

    protected override string? DefaultSchema => Schema;
}

public sealed class TestRecord : SoftDeletableEntity<Guid>
{
    public required string Name { get; set; }

    public decimal Amount { get; set; }

    public string[] Tags { get; set; } = [];
}

internal sealed class TestDataActor(string actorId) : ICurrentActor
{
    public string ActorId { get; } = actorId;
}

internal sealed class MutableTimeProvider(DateTimeOffset utcNow) : TimeProvider
{
    public DateTimeOffset UtcNow { get; set; } = utcNow;

    public override DateTimeOffset GetUtcNow() => UtcNow;
}
