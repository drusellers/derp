using DERP.Abstractions;
using DERP.Data;
using DERP.Inventory;
using DERP.Purchasing;
using DERP.Vendors;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using ParadeDB.EntityFrameworkCore.Extensions;

namespace DERP.ProcureToPay;

public sealed record SupplierItemChange(Guid VendorId, Guid ItemId, int LeadTimeDays);

/// <summary>Authorized, audited supplier setup. The transaction-aware batch never commits its caller's transaction.</summary>
public sealed class SupplierItemSetup(TimeProvider clock, ICurrentActor actor, IOperationAuthorizer authorizer)
{
    public async Task<IReadOnlyList<SupplierItem>> SetInTransaction(NpgsqlTransaction transaction,
        IReadOnlyList<SupplierItemChange> changes, CancellationToken ct = default)
    {
        var connection = transaction.Connection ?? throw new ArgumentException("An active caller-owned transaction is required.");
        var audit = new AuditingSaveChangesInterceptor(clock, actor);
        DbContextOptions<T> Options<T>() where T : DbContext => new DbContextOptionsBuilder<T>()
            .UseNpgsql(connection, pg => pg.UseParadeDb()).AddInterceptors(audit).Options;
        await using var vendors = new VendorsDbContext(Options<VendorsDbContext>());
        await using var items = new InventoryDbContext(Options<InventoryDbContext>());
        await using var purchasing = new PurchasingDbContext(Options<PurchasingDbContext>());
        foreach (var db in new DbContext[] { vendors, items, purchasing }) await db.Database.UseTransactionAsync(transaction, ct);
        return await Apply(vendors, items, purchasing, changes, ct);
    }

    internal async Task<IReadOnlyList<SupplierItem>> Apply(VendorsDbContext vendors, InventoryDbContext items,
        PurchasingDbContext purchasing, IReadOnlyList<SupplierItemChange> changes, CancellationToken ct)
    {
        if (changes.Select(c => (c.VendorId, c.ItemId)).Distinct().Count() != changes.Count)
            throw new ArgumentException("Supplier/item pairs must be unique.");
        foreach (var change in changes)
        {
            if (change.VendorId == Guid.Empty || change.ItemId == Guid.Empty || change.LeadTimeDays is < 0 or > 3650)
                throw new ArgumentException("Valid vendor/item IDs and 0–3650 calendar days are required.");
        }
        foreach (var id in changes.Select(c => c.VendorId).Concat(changes.Select(c => c.ItemId)).Distinct())
            if (!await authorizer.IsAllowed("SetSupplierItem", id, ct)) throw new UnauthorizedAccessException("Supplier setup access denied.");
        if (changes.Count == 0) return [];
        // Batch domain revalidation: query count does not grow with the number of input links.
        var vendorIds = changes.Select(c => c.VendorId).Distinct().ToArray();
        var itemIds = changes.Select(c => c.ItemId).Distinct().ToArray();
        var activeVendors = await vendors.Vendors.Where(v => vendorIds.Contains(v.Id) && v.IsActive).Select(v => v.Id).ToListAsync(ct);
        var existingItems = await items.Items.Where(i => itemIds.Contains(i.Id)).Select(i => i.Id).ToListAsync(ct);
        if (activeVendors.Count != vendorIds.Length || existingItems.Count != itemIds.Length)
            throw new InvalidOperationException("An active vendor and existing item are required.");
        var rows = await purchasing.SupplierItems.Where(l => vendorIds.Contains(l.VendorId) && itemIds.Contains(l.ItemId)).ToListAsync(ct);
        var byPair = rows.ToDictionary(l => (l.VendorId, l.ItemId));
        var result = new List<SupplierItem>();
        var original = purchasing.Planning;
        try
        {
            purchasing.Planning = true;
            foreach (var change in changes)
            {
                if (!byPair.TryGetValue((change.VendorId, change.ItemId), out var row))
                {
                    row = new SupplierItem(change.VendorId, change.ItemId, change.LeadTimeDays);
                    purchasing.Add(row);
                }
                else if (row.LeadTimeDays != change.LeadTimeDays) row.SetLeadTime(change.LeadTimeDays);
                result.Add(row);
            }
            await purchasing.SaveChangesAsync(ct);
        }
        finally { purchasing.Planning = original; }
        return result;
    }
}
