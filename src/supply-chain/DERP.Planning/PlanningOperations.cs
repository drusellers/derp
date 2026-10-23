using System.Data;
using DERP.Abstractions;
using DERP.Inventory;
using DERP.Locations;
using DERP.Purchasing;
using DERP.Sales;
using DERP.Stock;
using DERP.Vendors;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DERP.Planning;

public sealed record PlanningIssue(string Code, Guid DocumentId, Guid? LineId, decimal? Quantity, string Explanation);
public sealed record StockEvidence(Guid MovementId, Guid Version);
public sealed record ShortagePreview(Guid ItemId, string ItemNumber, string StockingUnit, Guid LocationId,
    DateOnly PlanningDate, DateTimeOffset EvaluatedAt, Guid ItemVersion, Guid LocationVersion,
    decimal OnHand, IReadOnlyList<StockEvidence> StockEvidence, IReadOnlyList<PlanningSupply> Supply,
    IReadOnlyList<SupplierLeadTime> Suppliers, ShortageCalculation Calculation, IReadOnlyList<PlanningIssue> Issues)
{
    public bool IsComplete => Issues.Count == 0;
}

/// <summary>Current-snapshot, advisory planning. No historical as-of balance, reservations, writes or automatic buying.</summary>
public sealed class PlanningOperations(NpgsqlDataSource dataSource, TimeProvider timeProvider, IOperationAuthorizer authorizer)
{
    public async Task<ShortagePreview> PreviewShortages(Guid itemId, Guid locationId, DateOnly planningDate, CancellationToken ct = default)
    {
        if (itemId == Guid.Empty || locationId == Guid.Empty || planningDate == default)
            throw new ArgumentException("Item, location and planning date are required.");
        await Require("ReadPlanning", itemId, ct);
        await Require("ReadPlanning", locationId, ct);
        await Require("ReadStock", itemId, ct);
        await Require("ReadStock", locationId, ct);
        await Require("ReadSupplierItems", itemId, ct);
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        await using (var readOnly = new NpgsqlCommand("SET TRANSACTION READ ONLY", connection, transaction))
            await readOnly.ExecuteNonQueryAsync(ct);
        var preview = await PreviewInTransaction(connection, transaction, itemId, locationId, planningDate, ct);
        await transaction.CommitAsync(ct);
        return preview;
    }

    // Proposal commands use the very same facts/netting inside their serializable write transaction.
    internal async Task<ShortagePreview> PreviewInTransaction(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid itemId, Guid locationId, DateOnly planningDate, CancellationToken ct)
    {
        await Require("ReadPlanning", itemId, ct);
        await Require("ReadPlanning", locationId, ct);
        await Require("ReadStock", itemId, ct);
        await Require("ReadStock", locationId, ct);
        await Require("ReadSupplierItems", itemId, ct);
        DbContextOptions<T> Options<T>() where T : DbContext => new DbContextOptionsBuilder<T>().UseNpgsql(connection).Options;
        await using var inventory = new InventoryDbContext(Options<InventoryDbContext>());
        await using var locations = new LocationsDbContext(Options<LocationsDbContext>());
        await using var stock = new StockDbContext(Options<StockDbContext>());
        await using var sales = new SalesDbContext(Options<SalesDbContext>());
        await using var purchasing = new PurchasingDbContext(Options<PurchasingDbContext>());
        await using var vendors = new VendorsDbContext(Options<VendorsDbContext>());
        foreach (var context in new DbContext[] { inventory, locations, stock, sales, purchasing, vendors })
        {
            context.ChangeTracker.QueryTrackingBehavior = QueryTrackingBehavior.NoTracking;
            await context.Database.UseTransactionAsync(transaction, ct);
        }
        var item = await inventory.Items.SingleOrDefaultAsync(i => i.Id == itemId, ct)
            ?? throw new KeyNotFoundException("Item was not found.");
        var location = await locations.Locations.SingleOrDefaultAsync(l => l.Id == locationId, ct)
            ?? throw new KeyNotFoundException("Location was not found.");
        var evaluatedAt = timeProvider.GetUtcNow();
        var issues = new List<PlanningIssue>();
        var movements = await stock.Movements.Where(m => m.ItemId == itemId
            && (m.SourceLocationId == locationId || m.DestinationLocationId == locationId)).OrderBy(m => m.Id).ToListAsync(ct);
        var onHand = movements.Sum(m => (m.DestinationLocationId == locationId ? m.Quantity : 0m)
            - (m.SourceLocationId == locationId ? m.Quantity : 0m));
        if (onHand < 0) throw new InvalidOperationException("Negative stock cannot be treated as usable planning supply.");
        var supply = new List<PlanningSupply> { new("OnHand", locationId, location.Version, null, planningDate, onHand) };

        var orders = await sales.SalesOrders.Where(o => (o.Status == OrderStatus.Accepted || o.Status == OrderStatus.Closed)
            && o.Lines.Any(l => l.ItemId == itemId)).Include(o => o.Lines).OrderBy(o => o.Id).ToListAsync(ct);
        var lineIds = orders.SelectMany(o => o.Lines).Where(l => l.ItemId == itemId).Select(l => l.Id).ToArray();
        var schedules = await sales.LineSchedules.Where(s => lineIds.Contains(s.Id)).ToDictionaryAsync(s => s.Id, ct);
        var shipped = await sales.ShipmentLines.Where(l => lineIds.Contains(l.SalesOrderLineId))
            .GroupBy(l => l.SalesOrderLineId).Select(g => new { Id = g.Key, Quantity = g.Sum(l => l.Quantity) }).ToDictionaryAsync(g => g.Id, g => g.Quantity, ct);
        var demand = new List<PlanningDemand>();
        foreach (var order in orders)
        {
            // Fail closed rather than present an apparently complete plan with hidden demand omitted.
            await Require("ReadOrder", order.Id, ct);
            foreach (var line in order.Lines.Where(l => l.ItemId == itemId))
            {
                var remaining = line.Quantity - shipped.GetValueOrDefault(line.Id);
                if (remaining <= 0) continue;
                if (!schedules.TryGetValue(line.Id, out var schedule))
                {
                    issues.Add(new("UnscheduledDemand", order.Id, line.Id, remaining, "Outstanding SO demand has no need date/location; omitted from netting, not assumed zero."));
                    continue;
                }
                if (schedule.LocationId != locationId) continue;
                if (order.Status == OrderStatus.Closed)
                    issues.Add(new("ClosedOrderHasDemand", order.Id, line.Id, remaining, "Legacy closed order has unshipped demand; review its lifecycle explicitly."));
                demand.Add(new(order.Id, line.Id, order.Version, schedule.Version, schedule.NeedDate, remaining));
            }
        }

        // Only accepted POs represent committed incoming supply. Drafts never cover demand.
        var pos = await purchasing.PurchaseOrders.Where(o => o.Status == PurchaseOrderStatus.Accepted && o.Lines.Any(l => l.ItemId == itemId))
            .Include(o => o.Lines).OrderBy(o => o.Id).ToListAsync(ct);
        var poLineIds = pos.SelectMany(o => o.Lines).Where(l => l.ItemId == itemId).Select(l => l.Id).ToArray();
        var poSchedules = await purchasing.LineSchedules.Where(s => poLineIds.Contains(s.Id)).ToDictionaryAsync(s => s.Id, ct);
        var received = await purchasing.ReceiptLines.Where(l => poLineIds.Contains(l.PurchaseOrderLineId))
            .GroupBy(l => l.PurchaseOrderLineId).Select(g => new { Id = g.Key, Quantity = g.Sum(l => l.Quantity) }).ToDictionaryAsync(g => g.Id, g => g.Quantity, ct);
        foreach (var order in pos)
        {
            await Require("ReadPurchaseOrder", order.Id, ct);
            foreach (var line in order.Lines.Where(l => l.ItemId == itemId))
            {
                var remaining = line.Quantity - received.GetValueOrDefault(line.Id);
                if (remaining <= 0) continue;
                if (!poSchedules.TryGetValue(line.Id, out var schedule))
                {
                    issues.Add(new("UnscheduledSupply", order.Id, line.Id, remaining, "Accepted PO has no expected date/location; not counted as available supply."));
                    continue;
                }
                if (schedule.LocationId != locationId) continue;
                if (!location.IsActive || schedule.ExpectedDate < planningDate)
                {
                    issues.Add(new("UnavailableIncomingSupply", order.Id, line.Id, remaining,
                        "Receipt is overdue or destination inactive; receive or reschedule explicitly before counting it as supply."));
                    continue;
                }
                supply.Add(new("PurchaseOrderLine", line.Id, order.Version, schedule.Version, schedule.ExpectedDate, remaining));
            }
        }
        var supplierItems = await purchasing.SupplierItems.Where(s => s.ItemId == itemId).ToListAsync(ct);
        var vendorIds = supplierItems.Select(s => s.VendorId).ToArray();
        var eligibleVendors = await vendors.Vendors.Where(v => vendorIds.Contains(v.Id) && v.IsActive).ToDictionaryAsync(v => v.Id, ct);
        var suppliers = new List<SupplierLeadTime>();
        foreach (var row in supplierItems.Where(s => eligibleVendors.ContainsKey(s.VendorId)).OrderBy(s => s.VendorId))
        {
            await Require("ReadVendor", row.VendorId, ct);
            suppliers.Add(new(row.VendorId, row.Version, row.LeadTimeDays, eligibleVendors[row.VendorId].Version,
                row.UnitPrice, row.VendorItemNumber, row.IsPreferred));
        }
        var calculation = ShortagePolicy.Calculate(planningDate, demand, supply, suppliers);
        if (calculation.TotalShortage > 0 && suppliers.Count == 0)
            issues.Add(new("NoEligibleSupplier", itemId, null, calculation.TotalShortage, "No active supplier/item lead-time option is configured."));
        var preview = new ShortagePreview(itemId, item.Number, item.StockingUnit, locationId, planningDate, evaluatedAt,
            item.Version, location.Version, onHand, movements.Select(m => new StockEvidence(m.Id, m.Version)).ToArray(),
            supply.ToArray(), suppliers, calculation, issues);
        return preview;
    }

    private async Task Require(string operation, Guid resourceId, CancellationToken ct)
    {
        if (!await authorizer.IsAllowed(operation, resourceId, ct)) throw new UnauthorizedAccessException("Planning access denied; no partial plan is returned.");
    }
}
