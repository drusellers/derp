using Microsoft.EntityFrameworkCore;

namespace DERP.Warehouse.Tests;

public sealed class BinTests
{
    [Test]
    public void Facility_creates_a_default_bin_with_matching_ownership()
    {
        var warehouse = new WarehouseFacility("MAIN", "Main warehouse");
        var bin = warehouse.Bins.Single();
        Assert.Multiple(() =>
        {
            Assert.That(bin.Id, Is.EqualTo(warehouse.DefaultBinId));
            Assert.That(bin.WarehouseId, Is.EqualTo(warehouse.Id));
            Assert.That(bin.Code, Is.EqualTo("DEFAULT"));
            Assert.That(bin.IsActive, Is.True);
        });
    }

    [Test]
    public void Default_selection_requires_an_active_owned_bin_and_does_not_change_identity()
    {
        var warehouse = new WarehouseFacility("Main");
        var other = new WarehouseFacility("Other");
        var original = warehouse.DefaultBinId;
        var bin = warehouse.AddBin(" a-01 ", " Aisle one ");
        warehouse.ChangeDefaultBin(bin);
        Assert.Multiple(() =>
        {
            Assert.That(warehouse.DefaultBinId, Is.EqualTo(bin.Id));
            Assert.That(bin.Code, Is.EqualTo("A-01"));
            Assert.That(bin.Name, Is.EqualTo("Aisle one"));
            Assert.Throws<InvalidOperationException>(() => bin.Deactivate(warehouse));
            Assert.Throws<InvalidOperationException>(() => warehouse.ChangeDefaultBin(other.Bins.Single()));
        });
        var old = warehouse.Bins.Single(b => b.Id == original);
        old.Deactivate(warehouse);
        Assert.Throws<InvalidOperationException>(() => warehouse.ChangeDefaultBin(old));
        Assert.That(warehouse.DefaultBinId, Is.EqualTo(bin.Id));
    }

    [Test]
    public void Bin_codes_are_scoped_to_the_warehouse_and_membership_is_immutable()
    {
        var first = new WarehouseFacility("First");
        var second = new WarehouseFacility("Second");
        var a = first.AddBin("a", "First bin");
        var b = second.AddBin("a", "Other bin");
        Assert.Multiple(() =>
        {
            Assert.That(a.Code, Is.EqualTo(b.Code));
            Assert.That(a.WarehouseId, Is.Not.EqualTo(b.WarehouseId));
            Assert.That(typeof(Bin).GetProperty(nameof(Bin.WarehouseId))!.SetMethod!.IsPrivate, Is.True);
            Assert.Throws<InvalidOperationException>(() => first.AddBin(" A ", "Duplicate"));
            Assert.Throws<InvalidOperationException>(() => a.Deactivate(second));
        });
    }

    [Test]
    public void Inactive_facilities_cannot_add_bins_but_keep_their_default()
    {
        var warehouse = new WarehouseFacility("Main");
        var binId = warehouse.DefaultBinId;
        warehouse.Deactivate();
        Assert.Throws<InvalidOperationException>(() => warehouse.AddBin("A", "A"));
        Assert.That(warehouse.DefaultBinId, Is.EqualTo(binId));
    }

    [Test]
    public void Bin_model_uses_scoped_unique_codes_and_required_warehouse_relationship()
    {
        using var db = new WarehouseDbContext(new DbContextOptionsBuilder<WarehouseDbContext>()
            .UseNpgsql("Host=localhost;Database=model_only").Options);
        var entity = db.Model.FindEntityType(typeof(Bin))!;
        Assert.Multiple(() =>
        {
            Assert.That(entity.GetSchema(), Is.EqualTo("warehouse"));
            Assert.That(entity.GetIndexes().Any(i => i.IsUnique &&
                i.Properties.Select(p => p.Name).SequenceEqual(new[] { "WarehouseId", "Code" })), Is.True);
            Assert.That(entity.FindProperty(nameof(Bin.Version))!.IsConcurrencyToken, Is.True);
            Assert.That(entity.GetForeignKeys().Single().DeleteBehavior, Is.EqualTo(DeleteBehavior.Restrict));
        });
    }
}
