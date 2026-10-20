using DERP.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace DERP.Inventory.Tests;

[TestFixture]
[NonParallelizable]
public sealed class InventoryPostgresTests
{
    private static string ConnectionString =>
        Environment.GetEnvironmentVariable("DERP_INVENTORY_TEST_POSTGRES_CONNECTION_STRING")
        ?? "Host=localhost;Port=54329;Database=derp_inventory_test;Username=derp;Password=derp;Include Error Detail=true";

    private ServiceProvider services = null!;

    [SetUp]
    public async Task RecreateDatabase()
    {
        var collection = new ServiceCollection();
        collection.AddDerpInventory(options =>
        {
            options.ConnectionString = ConnectionString;
            options.EnableRetryOnFailure = false;
        });
        services = collection.BuildServiceProvider(validateScopes: true);
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<InventoryDbContext>();
        await db.Database.EnsureDeletedAsync();
        await db.Database.EnsureCreatedAsync();
    }

    [TearDown]
    public async Task TearDown() => await services.DisposeAsync();

    [Test]
    public async Task Item_round_trips_with_mapping_price_precision_and_auditing()
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<InventoryDbContext>();
        var item = new Item("Widget", 12.3456m, "A widget");
        db.Add(item);
        await db.SaveChangesAsync();
        var version = item.Version;
        db.ChangeTracker.Clear();
        var stored = await db.Items.SingleAsync(i => i.Id == item.Id);
        var model = db.Model.FindEntityType(typeof(Item))!;
        Assert.Multiple(() =>
        {
            Assert.That(model.GetSchema(), Is.EqualTo("inventory"));
            Assert.That(model.GetTableName(), Is.EqualTo("items"));
            Assert.That(model.FindProperty(nameof(Item.Id))!.GetColumnType(), Is.EqualTo("uuid"));
            Assert.That(model.FindProperty(nameof(Item.Number))!.GetColumnName(), Is.EqualTo("item_number"));
            Assert.That(model.FindProperty(nameof(Item.StandardPrice))!.GetPrecision(), Is.EqualTo(DerpDataDefaults.MoneyPrecision));
            Assert.That(model.FindProperty(nameof(Item.StandardPrice))!.GetScale(), Is.EqualTo(DerpDataDefaults.MoneyScale));
            Assert.That(model.FindProperty(nameof(Item.Version))!.IsConcurrencyToken, Is.True);
            Assert.That(stored.Number, Is.EqualTo("000001"));
            Assert.That(stored.Name, Is.EqualTo("Widget"));
            Assert.That(stored.Description, Is.EqualTo("A widget"));
            Assert.That(stored.StandardPrice, Is.EqualTo(12.3456m));
            Assert.That(stored.CreatedBy, Is.EqualTo("system"));
            Assert.That(stored.CreatedAt, Is.Not.EqualTo(default(DateTimeOffset)));
        });
        stored.ChangeNumber("WIDGET-1");
        stored.ChangeStandardPrice(20.1234m);
        stored.ChangeDescription(null);
        stored.Rename("Better widget");
        db.SaveChanges();
        db.ChangeTracker.Clear();
        stored = await db.Items.SingleAsync(i => i.Id == item.Id);
        Assert.Multiple(() =>
        {
            Assert.That(stored.Number, Is.EqualTo("WIDGET-1"));
            Assert.That(stored.Name, Is.EqualTo("Better widget"));
            Assert.That(stored.Description, Is.Null);
            Assert.That(stored.StandardPrice, Is.EqualTo(20.1234m));
            Assert.That(stored.ModifiedBy, Is.EqualTo("system"));
            Assert.That(stored.ModifiedAt, Is.Not.Null);
            Assert.That(stored.Version, Is.Not.EqualTo(version));
        });
    }

    [Test]
    public async Task Manual_public_numbers_override_generation_without_consuming_sequence()
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<InventoryDbContext>();
        var manual = new Item("Manual");
        manual.ChangeNumber("manual-1");
        db.Add(manual);
        await db.SaveChangesAsync();
        var first = new Item("First");
        db.Add(first);
        await db.SaveChangesAsync();
        var second = new Item("Second");
        db.Add(second);
        await db.SaveChangesAsync();
        Assert.Multiple(() =>
        {
            Assert.That(manual.Number, Is.EqualTo("MANUAL-1"));
            Assert.That(first.Number, Is.EqualTo("000001"));
            Assert.That(second.Number, Is.EqualTo("000002"));
        });
    }

    [Test]
    public async Task Large_sequence_values_are_not_truncated()
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<InventoryDbContext>();
        await db.Database.ExecuteSqlRawAsync("ALTER SEQUENCE inventory.item_number_seq RESTART WITH 1000000");
        var item = new Item("Widget");
        db.Add(item);
        await db.SaveChangesAsync();
        Assert.That(item.Number, Is.EqualTo("1000000"));
    }

    [Test]
    public async Task Duplicate_public_number_is_rejected_on_insert_and_edit()
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<InventoryDbContext>();
        var first = new Item("WIDGET", "Widget");
        var second = new Item("OTHER", "Widget");
        db.AddRange(first, second);
        await db.SaveChangesAsync();
        db.Add(new Item(" widget ", "Duplicate"));
        AssertUniqueViolation(Assert.ThrowsAsync<DbUpdateException>(async () => await db.SaveChangesAsync())!);
        db.ChangeTracker.Clear();
        second = await db.Items.SingleAsync(i => i.Id == second.Id);
        second.ChangeNumber(" widget ");
        AssertUniqueViolation(Assert.ThrowsAsync<DbUpdateException>(async () => await db.SaveChangesAsync())!);
    }

    [Test]
    public async Task Stale_item_edits_raise_concurrency_error()
    {
        await using var firstScope = services.CreateAsyncScope();
        await using var secondScope = services.CreateAsyncScope();
        var first = firstScope.ServiceProvider.GetRequiredService<InventoryDbContext>();
        var second = secondScope.ServiceProvider.GetRequiredService<InventoryDbContext>();
        first.Add(new Item("Widget"));
        await first.SaveChangesAsync();
        var a = await first.Items.SingleAsync();
        var b = await second.Items.SingleAsync();
        a.ChangeNumber("WIDGET");
        await first.SaveChangesAsync();
        b.ChangeStandardPrice(10m);
        Assert.ThrowsAsync<DbUpdateConcurrencyException>(async () => await second.SaveChangesAsync());
    }

    [Test]
    public async Task Concurrent_creates_receive_distinct_numbers()
    {
        var numbers = await Task.WhenAll(Enumerable.Range(0, 6).Select(async i =>
        {
            await using var scope = services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<InventoryDbContext>();
            var item = new Item($"Item {i}");
            db.Add(item);
            await db.SaveChangesAsync();
            return item.Number;
        }));
        Assert.That(numbers.Order(), Is.EqualTo(Enumerable.Range(1, 6).Select(i => i.ToString("D6"))));
    }

    [TestCase("UPDATE inventory.items SET item_number = 'lowercase'")]
    [TestCase("UPDATE inventory.items SET name = '   '")]
    [TestCase("UPDATE inventory.items SET standard_price = -1")]
    [TestCase("UPDATE inventory.items SET standard_price = 'NaN'::numeric")]
    public async Task Database_rejects_invalid_direct_writes(string sql)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<InventoryDbContext>();
        db.Add(new Item("Widget"));
        await db.SaveChangesAsync();
        var exception = Assert.ThrowsAsync<PostgresException>(async () => await db.Database.ExecuteSqlRawAsync(sql));
        Assert.That(exception!.SqlState, Is.EqualTo(PostgresErrorCodes.CheckViolation));
    }

    [Test]
    public async Task Measurement_profiles_round_trip_update_independently_and_detect_stale_writes()
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<InventoryDbContext>();
        var item = new Item("Widget", stockingUnit: "EA");
        var profile = item.AddPackagedMeasurements(12m, 120m, 80m, 200m, LengthUnit.Millimeter, 450m, MassUnit.Gram);
        db.Add(item);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var stored = await db.Items.Include(i => i.MeasurementProfiles).SingleAsync();
        var loaded = stored.MeasurementProfiles.Single();
        var version = loaded.Version;
        Assert.Multiple(() =>
        {
            Assert.That(loaded.Quantity, Is.EqualTo(12m));
            Assert.That(loaded.Presentation, Is.EqualTo(ItemPresentation.Packaged));
            Assert.That(loaded.DimensionUnit, Is.EqualTo(LengthUnit.Millimeter));
            Assert.That(loaded.WeightUnit, Is.EqualTo(MassUnit.Gram));
            Assert.That(loaded.BoundingVolume, Is.EqualTo(1920000m));
            Assert.That(loaded.Weight, Is.EqualTo(450m));
            Assert.That(loaded.CreatedBy, Is.EqualTo("system"));
        });

        await using var otherScope = services.CreateAsyncScope();
        var other = otherScope.ServiceProvider.GetRequiredService<InventoryDbContext>();
        var stale = await other.MeasurementProfiles.SingleAsync();
        loaded.ChangeMeasurements(1m, 2m, 3m, LengthUnit.Foot, 4m, MassUnit.Pound);
        await db.SaveChangesAsync();
        Assert.That(loaded.Version, Is.Not.EqualTo(version));
        Assert.That(loaded.ModifiedBy, Is.EqualTo("system"));
        stale.ChangeMeasurements(1m, 1m, 1m, LengthUnit.Inch, 1m, MassUnit.Ounce);
        Assert.ThrowsAsync<DbUpdateConcurrencyException>(async () => await other.SaveChangesAsync());

        db.ChangeTracker.Clear();
        loaded = await db.MeasurementProfiles.SingleAsync();
        Assert.That(loaded.BoundingVolumeUnit, Is.EqualTo(VolumeUnit.CubicFoot));
        Assert.That(loaded.BoundingVolume, Is.EqualTo(6m));
        db.Entry(loaded).Property(p => p.Quantity).CurrentValue = 24m;
        Assert.ThrowsAsync<InvalidOperationException>(async () => await db.SaveChangesAsync());
        db.ChangeTracker.Clear();
        stored = await db.Items.Include(i => i.MeasurementProfiles).SingleAsync();
        stored.RemoveMeasurementProfile(profile.Id);
        await db.SaveChangesAsync();
        Assert.That(await db.MeasurementProfiles.CountAsync(), Is.Zero);
    }

    [Test]
    public async Task Database_rejects_duplicate_measurement_scopes_and_missing_items()
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<InventoryDbContext>();
        var item = new Item("Widget");
        item.AddPackagedMeasurements(1m, 1m, 1m, 1m, LengthUnit.Inch, 1m, MassUnit.Pound);
        db.Add(item);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        // An unloaded collection cannot detect duplicates; the database remains authoritative.
        var unloaded = await db.Items.SingleAsync();
        unloaded.AddPackagedMeasurements(1m, 2m, 2m, 2m, LengthUnit.Inch, 2m, MassUnit.Pound);
        AssertUniqueViolation(Assert.ThrowsAsync<DbUpdateException>(async () => await db.SaveChangesAsync())!);
        db.ChangeTracker.Clear();
        var exception = Assert.ThrowsAsync<PostgresException>(async () =>
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE inventory.item_measurement_profiles SET item_id = {Guid.NewGuid()}"));
        Assert.That(exception!.SqlState, Is.EqualTo(PostgresErrorCodes.ForeignKeyViolation));
        await db.Items.ExecuteDeleteAsync();
        Assert.That(await db.MeasurementProfiles.CountAsync(), Is.Zero);
    }

    [TestCase("height = 0")]
    [TestCase("width = -1")]
    [TestCase("length = 'NaN'")]
    [TestCase("weight = 'NaN'")]
    [TestCase("quantity = 0")]
    [TestCase("quantity = 'NaN'")]
    [TestCase("dimension_unit = 'Kilogram'")]
    [TestCase("weight_unit = 'Meter'")]
    [TestCase("presentation = 'Bare'")]
    public async Task Database_rejects_invalid_measurement_writes(string assignment)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<InventoryDbContext>();
        var item = new Item("Widget");
        item.AddPackagedMeasurements(1m, 1m, 1m, 1m, LengthUnit.Meter, 1m, MassUnit.Kilogram);
        db.Add(item);
        await db.SaveChangesAsync();
        // Assignment comes only from the fixed TestCase literals above.
        var sql = $"UPDATE inventory.item_measurement_profiles SET {assignment}";
        var exception = Assert.ThrowsAsync<PostgresException>(async () => await db.Database.ExecuteSqlRawAsync(sql));
        Assert.That(exception!.SqlState, Is.EqualTo(PostgresErrorCodes.CheckViolation));
    }

    private static void AssertUniqueViolation(DbUpdateException exception) =>
        Assert.That(((PostgresException)exception.InnerException!).SqlState, Is.EqualTo(PostgresErrorCodes.UniqueViolation));
}
