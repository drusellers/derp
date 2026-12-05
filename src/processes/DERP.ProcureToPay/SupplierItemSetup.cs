using DERP.Abstractions;
using DERP.Data;
using DERP.Inventory;
using DERP.Purchasing;
using DERP.Vendors;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using ParadeDB.EntityFrameworkCore.Extensions;

namespace DERP.ProcureToPay;

public sealed record SupplierItemChange(Guid VendorId, Guid ItemId, int LeadTimeDays,
    decimal UnitPrice, string VendorItemNumber, bool IsPreferred = false, Guid? ExpectedVersion = null);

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
        if (changes.Where(c => c.IsPreferred).GroupBy(c => c.ItemId).Any(g => g.Count() > 1))
            throw new ArgumentException("Only one preferred vendor per item may be selected in a batch.");
        foreach (var change in changes)
        {
            var validated = new SupplierItem(change.VendorId, change.ItemId, change.LeadTimeDays);
            validated.SetCommercialTerms(change.UnitPrice, change.VendorItemNumber, change.IsPreferred);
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
        // All setup writers fence on item rows, including when no supplier link exists yet.
        await items.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT id FROM inventory.items WHERE id = ANY({itemIds}) ORDER BY id FOR UPDATE", ct);
        var rows = await purchasing.SupplierItems.Where(l => itemIds.Contains(l.ItemId)).ToListAsync(ct);
        var byPair = rows.ToDictionary(l => (l.VendorId, l.ItemId));
        foreach (var change in changes)
        {
            byPair.TryGetValue((change.VendorId, change.ItemId), out var existing);
            if (change.ExpectedVersion is { } expected && expected != (existing?.Version ?? Guid.Empty))
                throw new DbUpdateConcurrencyException("Supplier item changed; reload before saving.");
        }
        var preferredItems = changes.Where(c => c.IsPreferred).ToDictionary(c => c.ItemId, c => c.VendorId);
        var displaced = rows.Where(r => r.IsPreferred && preferredItems.TryGetValue(r.ItemId, out var next) && next != r.VendorId).ToArray();
        foreach (var row in displaced)
            if (!await authorizer.IsAllowed("SetSupplierItem", row.VendorId, ct)
                || !await authorizer.IsAllowed("SetSupplierItem", row.ItemId, ct))
                throw new UnauthorizedAccessException("Access to the displaced preferred supplier is required.");
        var result = new List<SupplierItem>();
        var original = purchasing.Planning;
        try
        {
            purchasing.Planning = true;
            // Clear before setting so the partial unique index never sees two preferred rows.
            foreach (var row in displaced) row.SetPreferred(false);
            if (displaced.Length > 0) await purchasing.SaveChangesAsync(ct);
            foreach (var change in changes)
            {
                if (!byPair.TryGetValue((change.VendorId, change.ItemId), out var row))
                {
                    row = new SupplierItem(change.VendorId, change.ItemId, change.LeadTimeDays);
                    purchasing.Add(row);
                }
                else if (row.LeadTimeDays != change.LeadTimeDays) row.SetLeadTime(change.LeadTimeDays);
                row.SetCommercialTerms(change.UnitPrice, change.VendorItemNumber, change.IsPreferred);
                result.Add(row);
            }
            await purchasing.SaveChangesAsync(ct);
        }
        finally { purchasing.Planning = original; }
        return result;
    }
}
