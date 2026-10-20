using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace DERP.Vendors.Tests;

[TestFixture]
[NonParallelizable]
public sealed class VendorsPostgresTests
{
    private static string ConnectionString =>
        Environment.GetEnvironmentVariable("DERP_VENDORS_TEST_POSTGRES_CONNECTION_STRING")
        ?? "Host=localhost;Port=54329;Database=derp_vendors_test;Username=derp;Password=derp;Include Error Detail=true";

    private ServiceProvider services = null!;

    [SetUp]
    public async Task RecreateDatabase()
    {
        var collection = new ServiceCollection();
        collection.AddDerpVendors(options =>
        {
            options.ConnectionString = ConnectionString;
            options.EnableRetryOnFailure = false;
        });
        services = collection.BuildServiceProvider(validateScopes: true);
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<VendorsDbContext>();
        await db.Database.EnsureDeletedAsync();
        await db.Database.EnsureCreatedAsync();
    }

    [TearDown]
    public async Task TearDown() => await services.DisposeAsync();

    [Test]
    public async Task Vendor_round_trips_with_schema_auditing_and_concurrency_conventions()
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<VendorsDbContext>();
        var vendor = new Vendor(" acme-001 ", "ACME");
        vendor.UpdateContact("Alice", "alice@example.com", "+1 555 0100");
        db.Vendors.Add(vendor);
        await db.SaveChangesAsync();
        var originalVersion = vendor.Version;
        db.ChangeTracker.Clear();

        var stored = await db.Vendors.SingleAsync(c => c.Number == Vendor.NormalizeNumber("acme-001"));
        Assert.Multiple(() =>
        {
            Assert.That(db.Model.FindEntityType(typeof(Vendor))!.GetSchema(), Is.EqualTo("vendors"));
            Assert.That(db.Model.FindEntityType(typeof(Vendor))!.FindProperty(nameof(Vendor.Version))!.IsConcurrencyToken, Is.True);
            Assert.That(stored.Id, Is.EqualTo(vendor.Id));
            Assert.That(stored.Name, Is.EqualTo("ACME"));
            Assert.That(stored.ContactName, Is.EqualTo("Alice"));
            Assert.That(stored.Email, Is.EqualTo("alice@example.com"));
            Assert.That(stored.Phone, Is.EqualTo("+1 555 0100"));
            Assert.That(stored.CreatedBy, Is.EqualTo("system"));
            Assert.That(stored.CreatedAt, Is.Not.EqualTo(default(DateTimeOffset)));
        });
        stored.Rename("ACME Corporation");
        stored.UpdateContact(null, null, null);
        db.SaveChanges(); // shared auditing also applies to synchronous saves
        db.ChangeTracker.Clear();
        stored = await db.Vendors.SingleAsync();
        Assert.Multiple(() =>
        {
            Assert.That(stored.Name, Is.EqualTo("ACME Corporation"));
            Assert.That(stored.ContactName, Is.Null);
            Assert.That(stored.Email, Is.Null);
            Assert.That(stored.Phone, Is.Null);
            Assert.That(stored.ModifiedBy, Is.EqualTo("system"));
            Assert.That(stored.ModifiedAt, Is.Not.Null);
            Assert.That(stored.Version, Is.Not.EqualTo(originalVersion));
        });
    }

    [Test]
    public async Task Vendor_numbers_are_unique_after_normalization_even_for_inactive_vendors()
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<VendorsDbContext>();
        var vendor = new Vendor("ACME", "ACME");
        vendor.Deactivate();
        db.Add(vendor);
        await db.SaveChangesAsync();
        db.Add(new Vendor(" acme ", "A different company"));
        var exception = Assert.ThrowsAsync<DbUpdateException>(async () => await db.SaveChangesAsync());
        Assert.That(((PostgresException)exception!.InnerException!).SqlState, Is.EqualTo(PostgresErrorCodes.UniqueViolation));
    }

    [Test]
    public async Task Names_and_emails_are_not_identity_keys()
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<VendorsDbContext>();
        var first = new Vendor("ACME-1", "ACME");
        var second = new Vendor("ACME-2", "ACME");
        first.UpdateContact(null, "billing@example.com", null);
        second.UpdateContact(null, "billing@example.com", null);
        db.AddRange(first, second);
        await db.SaveChangesAsync();
        Assert.That(await db.Vendors.CountAsync(), Is.EqualTo(2));
    }

    [Test]
    public async Task Inactive_vendors_remain_queryable_and_can_be_reactivated()
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<VendorsDbContext>();
        var vendor = new Vendor("ACME", "ACME");
        db.Add(vendor);
        await db.SaveChangesAsync();
        vendor.Deactivate();
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var stored = await db.Vendors.SingleAsync();
        Assert.Multiple(() =>
        {
            Assert.That(stored.IsActive, Is.False);
            Assert.That(stored.Id, Is.EqualTo(vendor.Id));
        });
        stored.Activate();
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        Assert.That(await db.Vendors.CountAsync(c => c.IsActive), Is.EqualTo(1));
    }

    [Test]
    public async Task Vendor_deletion_is_rejected_by_both_save_paths()
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<VendorsDbContext>();
        db.Add(new Vendor("ACME", "ACME"));
        await db.SaveChangesAsync();
        db.Remove(await db.Vendors.SingleAsync());
        Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
        Assert.ThrowsAsync<InvalidOperationException>(async () => await db.SaveChangesAsync());
        db.ChangeTracker.Clear();
        Assert.That(await db.Vendors.CountAsync(), Is.EqualTo(1));
    }

    [Test]
    public async Task Persisted_public_number_is_editable_without_changing_uuid()
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<VendorsDbContext>();
        var vendor = new Vendor("ACME", "ACME");
        db.Add(vendor);
        await db.SaveChangesAsync();
        var id = vendor.Id;
        var version = vendor.Version;
        vendor.ChangeNumber(" other ");
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var stored = await db.Vendors.SingleAsync(c => c.Id == id);
        Assert.Multiple(() =>
        {
            Assert.That(stored.Number, Is.EqualTo("OTHER"));
            Assert.That(stored.Version, Is.Not.EqualTo(version));
            Assert.That(stored.ModifiedBy, Is.EqualTo("system"));
        });
        Assert.That(await db.Vendors.AnyAsync(c => c.Number == "ACME"), Is.False);
    }

    [Test]
    public async Task Default_public_numbers_are_zero_padded_and_manual_numbers_do_not_consume_sequence()
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<VendorsDbContext>();
        var manual = new Vendor("Explicit");
        manual.ChangeNumber("MANUAL");
        db.Add(manual);
        await db.SaveChangesAsync();
        var first = new Vendor("First generated");
        db.Add(first);
        await db.SaveChangesAsync();
        var second = new Vendor("Second generated");
        db.Add(second);
        db.SaveChanges();
        Assert.Multiple(() =>
        {
            Assert.That(first.Number, Is.EqualTo("000001"));
            Assert.That(second.Number, Is.EqualTo("000002"));
            Assert.That(first.Id, Is.Not.EqualTo(second.Id));
        });
        first.ChangeNumber("preferred-001");
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        Assert.That((await db.Vendors.SingleAsync(c => c.Id == first.Id)).Number, Is.EqualTo("PREFERRED-001"));
    }

    [Test]
    public async Task Padding_is_a_minimum_width_and_does_not_truncate_large_sequence_values()
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<VendorsDbContext>();
        await db.Database.ExecuteSqlRawAsync("ALTER SEQUENCE vendors.vendor_number_seq RESTART WITH 1000000");
        var vendor = new Vendor("Large sequence");
        db.Add(vendor);
        await db.SaveChangesAsync();
        Assert.That(vendor.Number, Is.EqualTo("1000000"));
    }

    [Test]
    public async Task Database_default_also_numbers_direct_inserts()
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<VendorsDbContext>();
        var id = Guid.NewGuid();
        var version = Guid.NewGuid();
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"INSERT INTO vendors.vendors (id, name, is_active, created_at, version) VALUES ({id}, {"Direct insert"}, true, now(), {version})");
        Assert.That((await db.Vendors.SingleAsync(c => c.Id == id)).Number, Is.EqualTo("000001"));
    }

    [Test]
    public async Task Concurrent_creates_get_distinct_public_numbers()
    {
        var numbers = await Task.WhenAll(Enumerable.Range(0, 8).Select(async i =>
        {
            await using var scope = services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<VendorsDbContext>();
            var vendor = new Vendor($"Vendor {i}");
            db.Add(vendor);
            await db.SaveChangesAsync();
            return vendor.Number;
        }));
        Assert.Multiple(() =>
        {
            Assert.That(numbers.Distinct().Count(), Is.EqualTo(8));
            Assert.That(numbers.Order(), Is.EqualTo(Enumerable.Range(1, 8).Select(i => i.ToString("D6"))));
        });
    }

    [Test]
    public async Task Renumbering_cannot_duplicate_another_vendors_public_key()
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<VendorsDbContext>();
        var first = new Vendor("FIRST", "First");
        var second = new Vendor("SECOND", "Second");
        db.AddRange(first, second);
        await db.SaveChangesAsync();
        second.ChangeNumber(" first ");
        var exception = Assert.ThrowsAsync<DbUpdateException>(async () => await db.SaveChangesAsync());
        Assert.That(((PostgresException)exception!.InnerException!).SqlState, Is.EqualTo(PostgresErrorCodes.UniqueViolation));
    }

    [Test]
    public async Task Manual_numeric_collision_fails_uniqueness_and_sequence_is_not_rolled_back()
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<VendorsDbContext>();
        db.Add(new Vendor("000001", "Manually reserved"));
        await db.SaveChangesAsync();
        db.Add(new Vendor("Collides"));
        var exception = Assert.ThrowsAsync<DbUpdateException>(async () => await db.SaveChangesAsync());
        Assert.That(((PostgresException)exception!.InnerException!).SqlState, Is.EqualTo(PostgresErrorCodes.UniqueViolation));
        db.ChangeTracker.Clear();
        var next = new Vendor("Next");
        db.Add(next);
        await db.SaveChangesAsync();
        Assert.That(next.Number, Is.EqualTo("000002"));
    }

    [Test]
    public async Task Stale_vendor_edits_raise_a_concurrency_error()
    {
        await using var firstScope = services.CreateAsyncScope();
        await using var secondScope = services.CreateAsyncScope();
        var first = firstScope.ServiceProvider.GetRequiredService<VendorsDbContext>();
        var second = secondScope.ServiceProvider.GetRequiredService<VendorsDbContext>();
        first.Add(new Vendor("ACME", "ACME"));
        await first.SaveChangesAsync();
        var a = await first.Vendors.SingleAsync();
        var b = await second.Vendors.SingleAsync();
        a.Rename("First editor");
        await first.SaveChangesAsync();
        b.ChangeNumber("NEW-NUMBER");
        Assert.ThrowsAsync<DbUpdateConcurrencyException>(async () => await second.SaveChangesAsync());
    }

    [TestCase("vendor_number", "lowercase")]
    [TestCase("vendor_number", "WITH SPACE")]
    [TestCase("name", "   ")]
    [TestCase("contact_name", "")]
    [TestCase("email", "")]
    [TestCase("phone", "")]
    public async Task Database_constraints_reject_invalid_direct_writes(string column, string value)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<VendorsDbContext>();
        var vendor = new Vendor("ACME", "ACME");
        db.Add(vendor);
        await db.SaveChangesAsync();
        var sql = column switch
        {
            "vendor_number" => "UPDATE vendors.vendors SET vendor_number = {0} WHERE id = {1}",
            "name" => "UPDATE vendors.vendors SET name = {0} WHERE id = {1}",
            "contact_name" => "UPDATE vendors.vendors SET contact_name = {0} WHERE id = {1}",
            "email" => "UPDATE vendors.vendors SET email = {0} WHERE id = {1}",
            "phone" => "UPDATE vendors.vendors SET phone = {0} WHERE id = {1}",
            _ => throw new ArgumentOutOfRangeException(nameof(column)),
        };
        var exception = Assert.ThrowsAsync<PostgresException>(async () =>
            await db.Database.ExecuteSqlRawAsync(sql, value, vendor.Id));
        Assert.That(exception!.SqlState, Is.EqualTo(PostgresErrorCodes.CheckViolation));
    }
}
