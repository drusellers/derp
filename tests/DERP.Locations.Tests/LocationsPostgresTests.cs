using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace DERP.Locations.Tests;

[TestFixture]
[NonParallelizable]
public sealed class LocationsPostgresTests
{
    private static string ConnectionString =>
        Environment.GetEnvironmentVariable("DERP_LOCATIONS_TEST_POSTGRES_CONNECTION_STRING")
        ?? "Host=localhost;Port=54329;Database=derp_locations_test;Username=derp;Password=derp;Include Error Detail=true";

    private ServiceProvider services = null!;

    [SetUp]
    public async Task RecreateDatabase()
    {
        var collection = new ServiceCollection();
        collection.AddDerpLocations(options =>
        {
            options.ConnectionString = ConnectionString;
            options.EnableRetryOnFailure = false;
        });
        services = collection.BuildServiceProvider(validateScopes: true);
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LocationsDbContext>();
        await db.Database.EnsureDeletedAsync();
        await db.Database.EnsureCreatedAsync();
    }

    [TearDown]
    public async Task TearDown() => await services.DisposeAsync();

    [Test]
    public async Task Location_round_trips_with_schema_auditing_and_concurrency_conventions()
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LocationsDbContext>();
        var location = new Location(" acme-001 ", "ACME");
        db.Locations.Add(location);
        await db.SaveChangesAsync();
        var originalVersion = location.Version;
        db.ChangeTracker.Clear();

        var stored = await db.Locations.SingleAsync(c => c.Code == Location.NormalizeCode("acme-001"));
        Assert.Multiple(() =>
        {
            Assert.That(db.Model.FindEntityType(typeof(Location))!.GetSchema(), Is.EqualTo("locations"));
            Assert.That(db.Model.FindEntityType(typeof(Location))!.FindProperty(nameof(Location.Version))!.IsConcurrencyToken, Is.True);
            Assert.That(stored.Id, Is.EqualTo(location.Id));
            Assert.That(stored.Name, Is.EqualTo("ACME"));
            Assert.That(stored.CreatedBy, Is.EqualTo("system"));
            Assert.That(stored.CreatedAt, Is.Not.EqualTo(default(DateTimeOffset)));
        });
        stored.Rename("ACME Corporation");
        db.SaveChanges(); // shared auditing also applies to synchronous saves
        db.ChangeTracker.Clear();
        stored = await db.Locations.SingleAsync();
        Assert.Multiple(() =>
        {
            Assert.That(stored.Name, Is.EqualTo("ACME Corporation"));
            Assert.That(stored.ModifiedBy, Is.EqualTo("system"));
            Assert.That(stored.ModifiedAt, Is.Not.Null);
            Assert.That(stored.Version, Is.Not.EqualTo(originalVersion));
        });
    }

    [Test]
    public async Task Location_codes_are_unique_after_normalization_even_for_inactive_locations()
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LocationsDbContext>();
        var location = new Location("ACME", "ACME");
        location.Deactivate();
        db.Add(location);
        await db.SaveChangesAsync();
        db.Add(new Location(" acme ", "A different stockroom"));
        var exception = Assert.ThrowsAsync<DbUpdateException>(async () => await db.SaveChangesAsync());
        Assert.That(((PostgresException)exception!.InnerException!).SqlState, Is.EqualTo(PostgresErrorCodes.UniqueViolation));
    }

    [Test]
    public async Task Names_are_not_identity_keys()
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LocationsDbContext>();
        var first = new Location("ACME-1", "ACME");
        var second = new Location("ACME-2", "ACME");
        db.AddRange(first, second);
        await db.SaveChangesAsync();
        Assert.That(await db.Locations.CountAsync(), Is.EqualTo(2));
    }

    [Test]
    public async Task Inactive_locations_remain_queryable_and_can_be_reactivated()
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LocationsDbContext>();
        var location = new Location("ACME", "ACME");
        db.Add(location);
        await db.SaveChangesAsync();
        location.Deactivate();
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var stored = await db.Locations.SingleAsync();
        Assert.Multiple(() =>
        {
            Assert.That(stored.IsActive, Is.False);
            Assert.That(stored.Id, Is.EqualTo(location.Id));
        });
        stored.Activate();
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        Assert.That(await db.Locations.CountAsync(c => c.IsActive), Is.EqualTo(1));
    }

    [Test]
    public async Task Location_deletion_is_rejected_by_both_save_paths()
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LocationsDbContext>();
        db.Add(new Location("ACME", "ACME"));
        await db.SaveChangesAsync();
        db.Remove(await db.Locations.SingleAsync());
        Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
        Assert.ThrowsAsync<InvalidOperationException>(async () => await db.SaveChangesAsync());
        db.ChangeTracker.Clear();
        Assert.That(await db.Locations.CountAsync(), Is.EqualTo(1));
    }

    [Test]
    public async Task Persisted_public_code_is_editable_without_changing_uuid()
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LocationsDbContext>();
        var location = new Location("ACME", "ACME");
        db.Add(location);
        await db.SaveChangesAsync();
        var id = location.Id;
        var version = location.Version;
        location.ChangeCode(" other ");
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var stored = await db.Locations.SingleAsync(c => c.Id == id);
        Assert.Multiple(() =>
        {
            Assert.That(stored.Code, Is.EqualTo("OTHER"));
            Assert.That(stored.Version, Is.Not.EqualTo(version));
            Assert.That(stored.ModifiedBy, Is.EqualTo("system"));
        });
        Assert.That(await db.Locations.AnyAsync(c => c.Code == "ACME"), Is.False);
    }

    [Test]
    public async Task Default_public_codes_are_zero_padded_and_manual_codes_do_not_consume_sequence()
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LocationsDbContext>();
        var manual = new Location("Explicit");
        manual.ChangeCode("MANUAL");
        db.Add(manual);
        await db.SaveChangesAsync();
        var first = new Location("First generated");
        db.Add(first);
        await db.SaveChangesAsync();
        var second = new Location("Second generated");
        db.Add(second);
        db.SaveChanges();
        Assert.Multiple(() =>
        {
            Assert.That(first.Code, Is.EqualTo("000001"));
            Assert.That(second.Code, Is.EqualTo("000002"));
            Assert.That(first.Id, Is.Not.EqualTo(second.Id));
        });
        first.ChangeCode("preferred-001");
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        Assert.That((await db.Locations.SingleAsync(c => c.Id == first.Id)).Code, Is.EqualTo("PREFERRED-001"));
    }

    [Test]
    public async Task Padding_is_a_minimum_width_and_does_not_truncate_large_sequence_values()
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LocationsDbContext>();
        await db.Database.ExecuteSqlRawAsync("ALTER SEQUENCE locations.location_code_seq RESTART WITH 1000000");
        var location = new Location("Large sequence");
        db.Add(location);
        await db.SaveChangesAsync();
        Assert.That(location.Code, Is.EqualTo("1000000"));
    }

    [Test]
    public async Task Database_default_also_codes_direct_inserts()
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LocationsDbContext>();
        var id = Guid.NewGuid();
        var version = Guid.NewGuid();
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"INSERT INTO locations.locations (id, name, is_active, created_at, version) VALUES ({id}, {"Direct insert"}, true, now(), {version})");
        Assert.That((await db.Locations.SingleAsync(c => c.Id == id)).Code, Is.EqualTo("000001"));
    }

    [Test]
    public async Task Concurrent_creates_get_distinct_public_codes()
    {
        var codes = await Task.WhenAll(Enumerable.Range(0, 8).Select(async i =>
        {
            await using var scope = services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<LocationsDbContext>();
            var location = new Location($"Location {i}");
            db.Add(location);
            await db.SaveChangesAsync();
            return location.Code;
        }));
        Assert.Multiple(() =>
        {
            Assert.That(codes.Distinct().Count(), Is.EqualTo(8));
            Assert.That(codes.Order(), Is.EqualTo(Enumerable.Range(1, 8).Select(i => i.ToString("D6"))));
        });
    }

    [Test]
    public async Task Changing_code_cannot_duplicate_another_locations_public_key()
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LocationsDbContext>();
        var first = new Location("FIRST", "First");
        var second = new Location("SECOND", "Second");
        db.AddRange(first, second);
        await db.SaveChangesAsync();
        second.ChangeCode(" first ");
        var exception = Assert.ThrowsAsync<DbUpdateException>(async () => await db.SaveChangesAsync());
        Assert.That(((PostgresException)exception!.InnerException!).SqlState, Is.EqualTo(PostgresErrorCodes.UniqueViolation));
    }

    [Test]
    public async Task Manual_numeric_collision_fails_uniqueness_and_sequence_is_not_rolled_back()
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LocationsDbContext>();
        db.Add(new Location("000001", "Manually reserved"));
        await db.SaveChangesAsync();
        db.Add(new Location("Collides"));
        var exception = Assert.ThrowsAsync<DbUpdateException>(async () => await db.SaveChangesAsync());
        Assert.That(((PostgresException)exception!.InnerException!).SqlState, Is.EqualTo(PostgresErrorCodes.UniqueViolation));
        db.ChangeTracker.Clear();
        var next = new Location("Next");
        db.Add(next);
        await db.SaveChangesAsync();
        Assert.That(next.Code, Is.EqualTo("000002"));
    }

    [Test]
    public async Task Stale_location_edits_raise_a_concurrency_error()
    {
        await using var firstScope = services.CreateAsyncScope();
        await using var secondScope = services.CreateAsyncScope();
        var first = firstScope.ServiceProvider.GetRequiredService<LocationsDbContext>();
        var second = secondScope.ServiceProvider.GetRequiredService<LocationsDbContext>();
        first.Add(new Location("ACME", "ACME"));
        await first.SaveChangesAsync();
        var a = await first.Locations.SingleAsync();
        var b = await second.Locations.SingleAsync();
        a.Rename("First editor");
        await first.SaveChangesAsync();
        b.ChangeCode("NEW-NUMBER");
        Assert.ThrowsAsync<DbUpdateConcurrencyException>(async () => await second.SaveChangesAsync());
    }

    [TestCase("location_code", "lowercase")]
    [TestCase("location_code", "WITH SPACE")]
    [TestCase("name", "   ")]
    public async Task Database_constraints_reject_invalid_direct_writes(string column, string value)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LocationsDbContext>();
        var location = new Location("ACME", "ACME");
        db.Add(location);
        await db.SaveChangesAsync();
        var sql = column switch
        {
            "location_code" => "UPDATE locations.locations SET location_code = {0} WHERE id = {1}",
            "name" => "UPDATE locations.locations SET name = {0} WHERE id = {1}",
            _ => throw new ArgumentOutOfRangeException(nameof(column)),
        };
        var exception = Assert.ThrowsAsync<PostgresException>(async () =>
            await db.Database.ExecuteSqlRawAsync(sql, value, location.Id));
        Assert.That(exception!.SqlState, Is.EqualTo(PostgresErrorCodes.CheckViolation));
    }
}
