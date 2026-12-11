using System.Text.Json;
using DERP.Abstractions;
using DERP.EDI;
using DERP.Migrations;
using DERP.Vendors;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace DERP.EdiIntegration.Tests;

[NonParallelizable]
public sealed partial class PartnerOperationsTests
{
    private string connection = null!;
    private ServiceProvider provider = null!;
    private string directory = null!;
    private sealed class Actor : ICurrentActor { public string ActorId => "edi-test"; }
    private sealed class Authorizer : IOperationAuthorizer
    {
        public bool Allowed = true;
        public Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken cancellationToken = default) => Task.FromResult(Allowed);
    }
    private readonly Authorizer authorizer = new();

    [OneTimeSetUp]
    public async Task Setup()
    {
        connection = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("DERP_WEB_TEST_POSTGRES_CONNECTION_STRING")
            ?? ModuleContexts.DesignTimeConnection) { Database = "derp_edi_tests_" + Guid.NewGuid().ToString("N") }.ConnectionString;
        var contexts = ModuleContexts.CreateAll(connection);
        try { foreach (var db in contexts) await db.Database.MigrateAsync(); }
        finally { foreach (var db in contexts) await db.DisposeAsync(); }
        var services = new ServiceCollection();
        services.AddSingleton<ICurrentActor, Actor>();
        services.AddSingleton<IOperationAuthorizer>(authorizer);
        services.AddSingleton<DERP.Abstractions.Events.IEventPublisherFactory>(DERP.ApplicationComposition.EventPublisherComposition.Create(new Actor()));
        DERP.Customers.CustomersServiceCollectionExtensions.AddDerpCustomers(services, o => { o.ConnectionString = connection; o.EnableRetryOnFailure = false; });
        DERP.Inventory.InventoryServiceCollectionExtensions.AddDerpInventory(services, o => { o.ConnectionString = connection; o.EnableRetryOnFailure = false; });
        services.AddDerpVendors(o => { o.ConnectionString = connection; o.EnableRetryOnFailure = false; });
        services.AddDerpEdiIntegration(o => { o.ConnectionString = connection; o.EnableRetryOnFailure = false; });
        provider = services.BuildServiceProvider();
        directory = Path.Combine(Path.GetTempPath(), "derp-edi-import-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
    }

    [OneTimeTearDown]
    public async Task Cleanup()
    {
        await provider.DisposeAsync();
        await using var db = new EdiDbContext(ModuleContexts.Options<EdiDbContext>("edi", connection));
        await db.Database.EnsureDeletedAsync(); // Only our uniquely generated disposable database.
        Directory.Delete(directory, true);
    }

    private async Task<Guid> Vendor(bool active = true)
    {
        await using var scope = provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<VendorsDbContext>();
        var vendor = new Vendor("EDI-" + Guid.NewGuid().ToString("N")[..12], "EDI vendor");
        if (!active) vendor.Deactivate();
        db.Add(vendor); await db.SaveChangesAsync(); return vendor.Id;
    }

    private async Task<PartnerEnrollment> Save(TradingPartner p, Guid version, Guid vendor, bool active = true)
    {
        await using var scope = provider.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<PartnerOperations>().Save(p, version, vendor, active);
    }

    [Test]
    public async Task Enrollment_has_vendor_identity_audit_concurrency_and_retention()
    {
        var vendor = await Vendor();
        var p = Demo850Tests.Profile() with { Code = "MIXED-" + Guid.NewGuid().ToString("N")[..8] };
        var row = await Save(p, Guid.Empty, vendor);
        Assert.Multiple(() =>
        {
            Assert.That(row.Role, Is.EqualTo("Vendor"));
            Assert.That(row.VendorId, Is.EqualTo(vendor));
            Assert.That(row.Code, Is.EqualTo(p.Code.ToUpperInvariant()));
            Assert.That(row.CreatedBy, Is.EqualTo("edi-test"));
            Assert.That(row.CreatedAt, Is.Not.EqualTo(default(DateTimeOffset)));
        });
        var oldVersion = row.Version;
        row = await Save(p with { Remote = p.Remote with { InterchangeId = "CHANGED" } }, oldVersion, vendor);
        Assert.That(row.Version, Is.Not.EqualTo(oldVersion)); // Agreement-only edits fence the root.
        Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => Save(p, oldVersion, vendor));
        Assert.ThrowsAsync<ArgumentException>(() => Save(p with { Id = Guid.NewGuid(), Code = "OTHER" }, Guid.Empty, vendor));
        Assert.ThrowsAsync<ArgumentException>(() => Save(p, row.Version, Guid.NewGuid()));
        await using var scope = provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EdiDbContext>();
        var stored = await db.Partners.SingleAsync(x => x.Id == row.Id);
        Assert.That(stored.Profile().Remote.InterchangeId, Is.EqualTo("CHANGED"));
        db.Remove(stored);
        Assert.ThrowsAsync<InvalidOperationException>(async () => await db.SaveChangesAsync());
    }

    [Test]
    public async Task Inactive_new_vendor_and_denied_operations_are_rejected()
    {
        var p = Demo850Tests.Profile();
        var inactive = await Vendor(false);
        Assert.ThrowsAsync<ArgumentException>(() => Save(p, Guid.Empty, inactive));
        authorizer.Allowed = false;
        try
        {
            await using var scope = provider.CreateAsyncScope();
            var operations = scope.ServiceProvider.GetRequiredService<PartnerOperations>();
            Assert.ThrowsAsync<UnauthorizedAccessException>(async () => await operations.List());
            Assert.ThrowsAsync<UnauthorizedAccessException>(() => Save(p, Guid.Empty, inactive));
        }
        finally { authorizer.Allowed = true; }
    }

    [Test]
    public async Task Database_constraints_protect_role_vendor_FK_and_unique_code()
    {
        var vendor = await Vendor();
        var p = Demo850Tests.Profile() with { Code = "CONSTRAINT-" + Guid.NewGuid().ToString("N")[..8] };
        var row = await Save(p, Guid.Empty, vendor);
        var otherVendor = await Vendor();
        Assert.ThrowsAsync<DbUpdateException>(() => Save(p with { Id = Guid.NewGuid(), Code = p.Code.ToLowerInvariant() }, Guid.Empty, otherVendor));
        await using var sql = new NpgsqlConnection(connection);
        await sql.OpenAsync();
        async Task Change(string statement)
        {
            await using var command = new NpgsqlCommand(statement, sql);
            command.Parameters.AddWithValue("id", row.Id);
            await command.ExecuteNonQueryAsync();
        }
        Assert.ThrowsAsync<PostgresException>(() => Change("UPDATE edi.partners SET role = 'Customer' WHERE id = @id"));
        Assert.ThrowsAsync<PostgresException>(() => Change("UPDATE edi.partners SET vendor_id = NULL WHERE id = @id"));
        Assert.ThrowsAsync<PostgresException>(() => Change("UPDATE edi.partners SET vendor_id = '11111111-1111-1111-1111-111111111111' WHERE id = @id"));
        Assert.ThrowsAsync<PostgresException>(() => Change("DELETE FROM vendors.vendors WHERE id = (SELECT vendor_id FROM edi.partners WHERE id = @id)"));
        var raceVendor = await Vendor();
        async Task<bool> TrySave()
        {
            try { await Save(p with { Id = Guid.NewGuid(), Code = Guid.NewGuid().ToString("N") }, Guid.Empty, raceVendor); return true; }
            catch (Exception ex) when (ex is DbUpdateException or ArgumentException) { return false; }
        }
        Assert.That((await Task.WhenAll(TrySave(), TrySave())).Count(x => x), Is.EqualTo(1));
    }

    [Test]
    public async Task Explicit_import_is_atomic_repeatable_and_preserves_provenance_without_touching_files()
    {
        var p = Demo850Tests.Profile() with { Code = "LEGACY-" + Guid.NewGuid().ToString("N")[..8] };
        var legacy = new TradingPartnerEnrollment(p, Guid.NewGuid(), true, DateTimeOffset.UtcNow, "old-actor");
        var path = Path.Combine(directory, "partners.json");
        await File.WriteAllTextAsync(path, JsonSerializer.Serialize(new[] { legacy }, new JsonSerializerOptions(JsonSerializerDefaults.Web)));
        var original = await File.ReadAllBytesAsync(path);
        var catalog = new LegacyCatalog(directory);
        var batch = catalog.Read();
        async Task<int> Import(string hash)
        {
            await using var scope = provider.CreateAsyncScope();
            return await scope.ServiceProvider.GetRequiredService<PartnerOperations>().Import(catalog, hash);
        }
        Assert.ThrowsAsync<InvalidOperationException>(async () => await Import("old-fingerprint"));
        Assert.That(await Import(batch.Fingerprint), Is.EqualTo(1));
        Assert.That(await Import(batch.Fingerprint), Is.Zero);
        await using (var scope = provider.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<EdiDbContext>();
            var row = await db.Partners.AsNoTracking().SingleAsync(x => x.Id == p.Id);
            Assert.That(row.Role, Is.EqualTo("Unlinked"));
            Assert.That(row.VendorId, Is.Null);
            Assert.That(row.LegacyUpdatedBy, Is.EqualTo("old-actor"));
            Assert.That(row.CreatedBy, Is.EqualTo("edi-test"));
            await Save(p, row.Version, await Vendor());
        }
        var newProfile = p with { Id = Guid.NewGuid(), Code = "ROLLBACK-" + Guid.NewGuid().ToString("N")[..8] };
        await File.WriteAllTextAsync(path, JsonSerializer.Serialize(new[] { legacy with { Partner = newProfile }, legacy },
            new JsonSerializerOptions(JsonSerializerDefaults.Web)));
        Assert.ThrowsAsync<ArgumentException>(async () => await Import(catalog.Read().Fingerprint));
        await using (var scope = provider.CreateAsyncScope())
            Assert.That(await scope.ServiceProvider.GetRequiredService<EdiDbContext>().Partners.AnyAsync(x => x.Id == newProfile.Id), Is.False);
        await File.WriteAllBytesAsync(path, original);
        Assert.That(await File.ReadAllBytesAsync(path), Is.EqualTo(original));
    }

    [Test]
    public void Catalog_rejects_missing_malformed_oversized_and_duplicate_input()
    {
        var root = Path.Combine(directory, "invalid");
        Directory.CreateDirectory(root);
        var catalog = new LegacyCatalog(root);
        Assert.Throws<ArgumentException>(() => catalog.Read());
        File.WriteAllText(Path.Combine(root, "partners.json"), "{bad");
        Assert.Throws<ArgumentException>(() => catalog.Read());
        File.WriteAllText(Path.Combine(root, "partners.json"), new string(' ', 1_000_001));
        Assert.Throws<ArgumentException>(() => catalog.Read());
        var row = new TradingPartnerEnrollment(Demo850Tests.Profile(), Guid.NewGuid(), true, DateTimeOffset.UtcNow, "old");
        File.WriteAllText(Path.Combine(root, "partners.json"), JsonSerializer.Serialize(new[] { row, row }, new JsonSerializerOptions(JsonSerializerDefaults.Web)));
        Assert.Throws<ArgumentException>(() => catalog.Read());
    }
}
