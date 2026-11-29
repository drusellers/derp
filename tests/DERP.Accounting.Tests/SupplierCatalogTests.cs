using DERP.ProcureToPay;
using DERP.Vendors;
using Microsoft.EntityFrameworkCore;

namespace DERP.Accounting.Tests;

public sealed partial class PurchasingAccountingTests
{
    [Test]
    public async Task Supplier_catalog_preserves_zero_trims_SKU_and_rejects_stale_edits()
    {
        var initial = (await workflow.SupplierItems(item.Id)).Single();
        var link = await workflow.SetSupplierItem(vendor.Id, item.Id, 3, 0, "  VENDOR-KG  ", expectedVersion: initial.Version);
        var version = link.Version;
        var same = await workflow.SetSupplierItem(vendor.Id, item.Id, 3, 0, "VENDOR-KG", expectedVersion: version);
        Assert.That(same.Version, Is.EqualTo(version));
        var changed = await workflow.SetSupplierItem(vendor.Id, item.Id, 3, 2.1234m, "NEW-SKU", expectedVersion: version);
        Assert.That(changed.Version, Is.Not.EqualTo(version));
        Assert.ThrowsAsync<DbUpdateConcurrencyException>(async () =>
            await workflow.SetSupplierItem(vendor.Id, item.Id, 4, 9, "STALE", expectedVersion: version));
        var row = (await workflow.VendorItems(vendor.Id)).Single();
        Assert.Multiple(() =>
        {
            Assert.That(row.UnitPrice, Is.EqualTo(2.1234m));
            Assert.That(row.VendorItemNumber, Is.EqualTo("NEW-SKU"));
            Assert.That(row.StockingUnit, Is.EqualTo("KG"));
        });
        Assert.ThrowsAsync<ArgumentException>(async () => await workflow.SetSupplierItem(vendor.Id, item.Id, 0, 1, " "));
        Assert.ThrowsAsync<ArgumentOutOfRangeException>(async () => await workflow.SetSupplierItem(vendor.Id, item.Id, 0, 1.00001m, "SKU"));
    }

    [Test]
    public async Task Competing_preferred_writes_keep_one_source_and_displaced_supplier_requires_permission()
    {
        var other = new Vendor("Competing source");
        var vendors = contexts.OfType<VendorsDbContext>().Single();
        vendors.Add(other); await vendors.SaveChangesAsync();
        await workflow.SetSupplierItem(vendor.Id, item.Id, 1, 2, "FIRST", true);
        await workflow.SetSupplierItem(other.Id, item.Id, 1, 3, "SECOND");
        Assert.ThrowsAsync<UnauthorizedAccessException>(async () =>
            await Make(new DenySupplier(vendor.Id)).SetSupplierItem(other.Id, item.Id, 1, 3, "SECOND", true));
        Assert.That((await workflow.SupplierItems(item.Id)).Single(r => r.IsPreferred).VendorId, Is.EqualTo(vendor.Id));
        await Task.WhenAll(
            workflow.SetSupplierItem(vendor.Id, item.Id, 1, 2, "FIRST", true),
            workflow.SetSupplierItem(other.Id, item.Id, 1, 3, "SECOND", true));
        Assert.That((await workflow.SupplierItems(item.Id)).Count(r => r.IsPreferred), Is.EqualTo(1));
        Assert.ThrowsAsync<Npgsql.PostgresException>(async () =>
            await Po.Database.ExecuteSqlInterpolatedAsync($"UPDATE purchasing.supplier_items SET is_preferred = true WHERE item_id = {item.Id}"));
    }

    [Test]
    public async Task Inactive_preferred_supplier_remains_historical_but_does_not_create_a_fallback_preference()
    {
        var other = new Vendor("Alternate source");
        var vendors = contexts.OfType<VendorsDbContext>().Single();
        vendors.Add(other); await vendors.SaveChangesAsync();
        await workflow.SetSupplierItem(vendor.Id, item.Id, 2, 5, "PREFERRED", true);
        await workflow.SetSupplierItem(other.Id, item.Id, 3, 6, "ALTERNATE");
        vendor.Deactivate(); await vendors.SaveChangesAsync();
        var catalog = await workflow.SupplierItems(item.Id);
        Assert.That(catalog.Single(r => r.IsPreferred).VendorIsActive, Is.False);
        var eligible = (await Planner().PreviewShortages(item.Id, warehouse.Id, Date)).Suppliers;
        Assert.That(eligible.Single().VendorId, Is.EqualTo(other.Id));
        Assert.That(eligible.Single().IsPreferred, Is.False);
    }

    private sealed class DenySupplier(Guid vendorId) : DERP.Abstractions.IOperationAuthorizer
    {
        public Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken cancellationToken = default) =>
            Task.FromResult(operation != "SetSupplierItem" || resourceId != vendorId);
    }

    [Test]
    public async Task Preferred_supplier_switches_atomically_and_can_be_cleared()
    {
        var other = new Vendor("Second source");
        var vendors = contexts.OfType<VendorsDbContext>().Single();
        vendors.Add(other); await vendors.SaveChangesAsync();
        await workflow.SetSupplierItem(vendor.Id, item.Id, 2, 5, "FIRST", true);
        await workflow.SetSupplierItem(other.Id, item.Id, 3, 6, "SECOND", true);
        var rows = await workflow.SupplierItems(item.Id);
        Assert.That(rows.Single(r => r.IsPreferred).VendorId, Is.EqualTo(other.Id));
        await workflow.SetSupplierItem(other.Id, item.Id, 3, 6, "SECOND", false);
        Assert.That((await workflow.SupplierItems(item.Id)).Any(r => r.IsPreferred), Is.False);
        await using var connection = await source.OpenConnectionAsync();
        await using var tx = await connection.BeginTransactionAsync();
        Assert.ThrowsAsync<ArgumentException>(async () => await new SupplierItemSetup(new FixedTime(), new Actor("test"), new Allow())
            .SetInTransaction(tx, [new(vendor.Id, item.Id, 1, 1, "ONE", true), new(other.Id, item.Id, 1, 1, "TWO", true)]));
    }
}
