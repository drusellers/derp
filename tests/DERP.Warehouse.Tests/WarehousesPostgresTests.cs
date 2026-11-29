using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace DERP.Warehouse.Tests;

[TestFixture]
[NonParallelizable]
public sealed class WarehousesPostgresTests
{
    private string ConnectionString { get; set; } = "";

    private ServiceProvider services = null!;

    [SetUp]
    public async Task RecreateDatabase()
    {
        var settings = new NpgsqlConnectionStringBuilder(
            Environment.GetEnvironmentVariable("DERP_WAREHOUSE_TEST_POSTGRES_CONNECTION_STRING")
            ?? "Host=localhost;Port=54329;Username=derp;Password=derp;Include Error Detail=true")
        { Database = "derp_warehouse_test_" + Guid.NewGuid().ToString("N") };
        ConnectionString = settings.ConnectionString;
        var collection = new ServiceCollection();
        collection.AddDerpWarehouse(options =>
        {
            options.ConnectionString = ConnectionString;
            options.EnableRetryOnFailure = false;
        });
        services = collection.BuildServiceProvider(validateScopes: true);
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<WarehouseDbContext>();
        await db.Database.EnsureCreatedAsync();
    }

    [TearDown]
    public async Task TearDown()
    {
        if (services is null) return;
        await using (var scope = services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<WarehouseDbContext>().Database.EnsureDeletedAsync();
        await services.DisposeAsync();
    }

    [Test]
    public async Task Warehouse_round_trips_with_schema_auditing_and_concurrency_conventions()
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<WarehouseDbContext>();
        var warehouse = new WarehouseFacility(" acme-001 ", "ACME");
        db.Warehouses.Add(warehouse);
        await db.SaveChangesAsync();
        var originalVersion = warehouse.Version;
        db.ChangeTracker.Clear();

        var stored = await db.Warehouses.SingleAsync(c => c.Code == WarehouseFacility.NormalizeCode("acme-001"));
        Assert.Multiple(() =>
        {
            Assert.That(db.Model.FindEntityType(typeof(WarehouseFacility))!.GetSchema(), Is.EqualTo("warehouse"));
            Assert.That(db.Model.FindEntityType(typeof(WarehouseFacility))!.FindProperty(nameof(WarehouseFacility.Version))!.IsConcurrencyToken, Is.True);
            Assert.That(stored.Id, Is.EqualTo(warehouse.Id));
            Assert.That(stored.Name, Is.EqualTo("ACME"));
            Assert.That(stored.CreatedBy, Is.EqualTo("system"));
            Assert.That(stored.CreatedAt, Is.Not.EqualTo(default(DateTimeOffset)));
        });
        stored.Rename("ACME Corporation");
        db.SaveChanges(); // shared auditing also applies to synchronous saves
        db.ChangeTracker.Clear();
        stored = await db.Warehouses.SingleAsync();
        Assert.Multiple(() =>
        {
            Assert.That(stored.Name, Is.EqualTo("ACME Corporation"));
            Assert.That(stored.ModifiedBy, Is.EqualTo("system"));
            Assert.That(stored.ModifiedAt, Is.Not.Null);
            Assert.That(stored.Version, Is.Not.EqualTo(originalVersion));
        });
    }

    [Test]
    public async Task Warehouse_codes_are_unique_after_normalization_even_for_inactive_warehouses()
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<WarehouseDbContext>();
        var warehouse = new WarehouseFacility("ACME", "ACME");
        warehouse.Deactivate();
        db.Add(warehouse);
        await db.SaveChangesAsync();
        db.Add(new WarehouseFacility(" acme ", "A different stockroom"));
        var exception = Assert.ThrowsAsync<DbUpdateException>(async () => await db.SaveChangesAsync());
        Assert.That(((PostgresException)exception!.InnerException!).SqlState, Is.EqualTo(PostgresErrorCodes.UniqueViolation));
    }

    [Test]
    public async Task Names_are_not_identity_keys()
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<WarehouseDbContext>();
        var first = new WarehouseFacility("ACME-1", "ACME");
        var second = new WarehouseFacility("ACME-2", "ACME");
        db.AddRange(first, second);
        await db.SaveChangesAsync();
        Assert.That(await db.Warehouses.CountAsync(), Is.EqualTo(2));
    }

    [Test]
    public async Task Inactive_warehouses_remain_queryable_and_can_be_reactivated()
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<WarehouseDbContext>();
        var warehouse = new WarehouseFacility("ACME", "ACME");
        db.Add(warehouse);
        await db.SaveChangesAsync();
        warehouse.Deactivate();
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var stored = await db.Warehouses.SingleAsync();
        Assert.Multiple(() =>
        {
            Assert.That(stored.IsActive, Is.False);
            Assert.That(stored.Id, Is.EqualTo(warehouse.Id));
        });
        stored.Activate();
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        Assert.That(await db.Warehouses.CountAsync(c => c.IsActive), Is.EqualTo(1));
    }

    [Test]
    public async Task Warehouse_deletion_is_rejected_by_both_save_paths()
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<WarehouseDbContext>();
        db.Add(new WarehouseFacility("ACME", "ACME"));
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear(); // Test SaveChanges protection independently of EF's loaded-dependent guard.
        db.Remove(await db.Warehouses.SingleAsync());
        Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
        Assert.ThrowsAsync<InvalidOperationException>(async () => await db.SaveChangesAsync());
        db.ChangeTracker.Clear();
        Assert.That(await db.Warehouses.CountAsync(), Is.EqualTo(1));
    }

    [Test]
    public async Task Persisted_public_code_is_editable_without_changing_uuid()
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<WarehouseDbContext>();
        var warehouse = new WarehouseFacility("ACME", "ACME");
        db.Add(warehouse);
        await db.SaveChangesAsync();
        var id = warehouse.Id;
        var version = warehouse.Version;
        warehouse.ChangeCode(" other ");
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var stored = await db.Warehouses.SingleAsync(c => c.Id == id);
        Assert.Multiple(() =>
        {
            Assert.That(stored.Code, Is.EqualTo("OTHER"));
            Assert.That(stored.Version, Is.Not.EqualTo(version));
            Assert.That(stored.ModifiedBy, Is.EqualTo("system"));
        });
        Assert.That(await db.Warehouses.AnyAsync(c => c.Code == "ACME"), Is.False);
    }

    [Test]
    public async Task Default_public_codes_are_zero_padded_and_manual_codes_do_not_consume_sequence()
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<WarehouseDbContext>();
        var manual = new WarehouseFacility("Explicit");
        manual.ChangeCode("MANUAL");
        db.Add(manual);
        await db.SaveChangesAsync();
        var first = new WarehouseFacility("First generated");
        db.Add(first);
        await db.SaveChangesAsync();
        var second = new WarehouseFacility("Second generated");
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
        Assert.That((await db.Warehouses.SingleAsync(c => c.Id == first.Id)).Code, Is.EqualTo("PREFERRED-001"));
    }

    [Test]
    public async Task Padding_is_a_minimum_width_and_does_not_truncate_large_sequence_values()
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<WarehouseDbContext>();
        await db.Database.ExecuteSqlRawAsync("ALTER SEQUENCE warehouse.warehouse_code_seq RESTART WITH 1000000");
        var warehouse = new WarehouseFacility("Large sequence");
        db.Add(warehouse);
        await db.SaveChangesAsync();
        Assert.That(warehouse.Code, Is.EqualTo("1000000"));
    }

    [Test]
    public async Task Database_default_also_codes_direct_inserts()
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<WarehouseDbContext>();
        var id = Guid.NewGuid();
        var version = Guid.NewGuid();
        var bin = Guid.NewGuid();
        await using var transaction = await db.Database.BeginTransactionAsync();
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"INSERT INTO warehouse.warehouses (id, default_bin_id, name, is_active, created_at, version) VALUES ({id}, {bin}, {"Direct insert"}, true, now(), {version})");
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"INSERT INTO warehouse.bins (id, warehouse_id, bin_code, name, is_active, created_at, version) VALUES ({bin}, {id}, {"DEFAULT"}, {"Default bin"}, true, now(), {Guid.NewGuid()})");
        await transaction.CommitAsync();
        Assert.That((await db.Warehouses.SingleAsync(c => c.Id == id)).Code, Is.EqualTo("000001"));
    }

    [Test]
    public async Task Concurrent_creates_get_distinct_public_codes()
    {
        var codes = await Task.WhenAll(Enumerable.Range(0, 8).Select(async i =>
        {
            await using var scope = services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<WarehouseDbContext>();
            var warehouse = new WarehouseFacility($"WarehouseFacility {i}");
            db.Add(warehouse);
            await db.SaveChangesAsync();
            return warehouse.Code;
        }));
        Assert.Multiple(() =>
        {
            Assert.That(codes.Distinct().Count(), Is.EqualTo(8));
            Assert.That(codes.Order(), Is.EqualTo(Enumerable.Range(1, 8).Select(i => i.ToString("D6"))));
        });
    }

    [Test]
    public async Task Changing_code_cannot_duplicate_another_warehouses_public_key()
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<WarehouseDbContext>();
        var first = new WarehouseFacility("FIRST", "First");
        var second = new WarehouseFacility("SECOND", "Second");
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
        var db = scope.ServiceProvider.GetRequiredService<WarehouseDbContext>();
        db.Add(new WarehouseFacility("000001", "Manually reserved"));
        await db.SaveChangesAsync();
        db.Add(new WarehouseFacility("Collides"));
        var exception = Assert.ThrowsAsync<DbUpdateException>(async () => await db.SaveChangesAsync());
        Assert.That(((PostgresException)exception!.InnerException!).SqlState, Is.EqualTo(PostgresErrorCodes.UniqueViolation));
        db.ChangeTracker.Clear();
        var next = new WarehouseFacility("Next");
        db.Add(next);
        await db.SaveChangesAsync();
        Assert.That(next.Code, Is.EqualTo("000002"));
    }

    [Test]
    public async Task Stale_warehouse_edits_raise_a_concurrency_error()
    {
        await using var firstScope = services.CreateAsyncScope();
        await using var secondScope = services.CreateAsyncScope();
        var first = firstScope.ServiceProvider.GetRequiredService<WarehouseDbContext>();
        var second = secondScope.ServiceProvider.GetRequiredService<WarehouseDbContext>();
        first.Add(new WarehouseFacility("ACME", "ACME"));
        await first.SaveChangesAsync();
        var a = await first.Warehouses.SingleAsync();
        var b = await second.Warehouses.SingleAsync();
        a.Rename("First editor");
        await first.SaveChangesAsync();
        b.ChangeCode("NEW-NUMBER");
        Assert.ThrowsAsync<DbUpdateConcurrencyException>(async () => await second.SaveChangesAsync());
    }

    [TestCase("warehouse_code", "lowercase")]
    [TestCase("warehouse_code", "WITH SPACE")]
    [TestCase("name", "   ")]
    public async Task Database_constraints_reject_invalid_direct_writes(string column, string value)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<WarehouseDbContext>();
        var warehouse = new WarehouseFacility("ACME", "ACME");
        db.Add(warehouse);
        await db.SaveChangesAsync();
        var sql = column switch
        {
            "warehouse_code" => "UPDATE warehouse.warehouses SET warehouse_code = {0} WHERE id = {1}",
            "name" => "UPDATE warehouse.warehouses SET name = {0} WHERE id = {1}",
            _ => throw new ArgumentOutOfRangeException(nameof(column)),
        };
        var exception = Assert.ThrowsAsync<PostgresException>(async () =>
            await db.Database.ExecuteSqlRawAsync(sql, value, warehouse.Id));
        Assert.That(exception!.SqlState, Is.EqualTo(PostgresErrorCodes.CheckViolation));
    }
}
