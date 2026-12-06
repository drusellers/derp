using DERP.Abstractions;
using DERP.Purchasing;
using Microsoft.EntityFrameworkCore;

namespace DERP.ProcureToPay;

public sealed record SupplierItemInfo(Guid VendorId, Guid ItemId, string VendorNumber, string VendorName,
    bool VendorIsActive, int LeadTimeDays, Guid Version, decimal UnitPrice, string VendorItemNumber,
    bool IsPreferred, string ItemNumber, string ItemName, string StockingUnit);

public sealed partial class PurchasingAccounting
{
    private static DecisionGraph ScheduleGraph => new("SchedulePurchaseOrderLine", 1, "permitted",
        [new("permitted", "Actor may schedule this order and warehouse?", "state", "denied"),
         new("state", "Purchase order is draft or accepted?", "line", "blocked"),
         new("line", "Line belongs to this purchase order?", "schedule", "blocked"),
         new("schedule", "Receiving warehouse is active and expected date is on or after order date?", "scheduled", "blocked")],
        [new("scheduled", "Schedule delivery"), new("blocked", "Scheduling blocked"), new("denied", "Scheduling denied")]);

    public Task<PurchaseOperation> SchedulePurchaseOrderLine(Guid commandId, Guid orderId, Guid lineId, Guid warehouseId,
        DateOnly expectedDate, CancellationToken ct = default) => Run(async s =>
    {
        const string verb = "SchedulePurchaseOrderLine";
        await Require(verb, orderId, ct);
        await Require(verb, warehouseId, ct);
        var order = await Order(s, orderId, ct);
        var request = Request(new { lineId, warehouseId, expectedDate });
        if (await PreviousPurchase(s, commandId, orderId, verb, request, ct) is { } prior) return prior;
        var evaluation = Ready(await EvaluatePurchaseSchedule(s, order, lineId, warehouseId, expectedDate, true, ct));
        var schedule = await s.Purchasing.LineSchedules.SingleOrDefaultAsync(l => l.Id == lineId, ct);
        if (schedule is null) s.Purchasing.Add(new PurchaseLineSchedule(lineId, warehouseId, expectedDate));
        else schedule.Reschedule(warehouseId, expectedDate);
        return await RecordPurchase(s, commandId, order, verb, request, order.Status, evaluation,
            new { lineId, warehouseId, expectedDate }, ct);
    }, ct);

    private static async Task<DecisionEvaluation> EvaluatePurchaseSchedule(PurchasingSession s, PurchaseOrder order,
        Guid lineId, Guid warehouseId, DateOnly expectedDate, bool permitted, CancellationToken ct)
    {
        if (!permitted) return ScheduleGraph.Evaluate(_ => false);
        var valid = expectedDate != default && expectedDate >= order.OrderDate
            && await s.Warehouses.Warehouses.AnyAsync(l => l.Id == warehouseId && l.IsActive, ct);
        return ScheduleGraph.Evaluate(id => id switch
        {
            "permitted" => permitted, "state" => order.Status is PurchaseOrderStatus.Draft or PurchaseOrderStatus.Accepted,
            "line" => order.Lines.Any(l => l.Id == lineId), "schedule" => valid,
            _ => throw new InvalidOperationException("Unknown scheduling decision.")
        });
    }

    public Task<OperationPreview> ExplainPurchaseOrderLineSchedule(Guid orderId, Guid lineId, Guid warehouseId,
        DateOnly expectedDate, CancellationToken ct = default) => Run(async s =>
    {
        await Require("ReadPurchaseOrder", orderId, ct);
        var order = await InspectOrder(s, orderId, ct);
        var permitted = await authorizer.IsAllowed("SchedulePurchaseOrderLine", orderId, ct)
            && await authorizer.IsAllowed("SchedulePurchaseOrderLine", warehouseId, ct);
        return Preview(orderId, order.Version, "SchedulePurchaseOrderLine",
            await EvaluatePurchaseSchedule(s, order, lineId, warehouseId, expectedDate, permitted, ct));
    }, ct);

    public Task<IReadOnlyList<SupplierItemInfo>> SupplierItems(Guid itemId, int limit = 100, int offset = 0,
        CancellationToken ct = default) => SupplierCatalog(itemId, null, limit, offset, ct);

    public async Task<SupplierItemInfo?> GetSupplierItem(Guid vendorId, Guid itemId, CancellationToken ct = default) =>
        (await SupplierCatalog(itemId, vendorId, 1, 0, ct)).SingleOrDefault();

    public Task<IReadOnlyList<SupplierItemInfo>> VendorItems(Guid vendorId, int limit = 100, int offset = 0,
        CancellationToken ct = default) => SupplierCatalog(null, vendorId, limit, offset, ct);

    private Task<IReadOnlyList<SupplierItemInfo>> SupplierCatalog(Guid? itemId, Guid? vendorId, int limit, int offset,
        CancellationToken ct) => Run<IReadOnlyList<SupplierItemInfo>>(async s =>
    {
        if (itemId == Guid.Empty || vendorId == Guid.Empty || limit is < 1 or > 1000 || offset < 0)
            throw new ArgumentException("Valid master, limit 1–1000 and nonnegative offset are required.");
        await Require("ReadSupplierItems", itemId ?? vendorId!.Value, ct);
        if (itemId is { } item && !await s.Inventory.Items.AnyAsync(i => i.Id == item, ct))
            throw new KeyNotFoundException("Item was not found.");
        if (vendorId is { } vendor)
        {
            await Require("ReadVendor", vendor, ct);
            if (!await s.Vendors.Vendors.AnyAsync(v => v.Id == vendor, ct)) throw new KeyNotFoundException("Vendor was not found.");
        }
        var links = await s.Purchasing.SupplierItems.AsNoTracking()
            .Where(l => (itemId == null || l.ItemId == itemId) && (vendorId == null || l.VendorId == vendorId))
            .OrderBy(l => l.ItemId).ThenBy(l => l.VendorId).Skip(offset).Take(limit).ToListAsync(ct);
        foreach (var id in links.Select(l => l.ItemId).Distinct()) await Require("ReadSupplierItems", id, ct);
        foreach (var link in links) await Require("ReadVendor", link.VendorId, ct);
        var ids = links.Select(l => l.VendorId).ToArray();
        var vendors = await s.Vendors.Vendors.AsNoTracking().Where(v => ids.Contains(v.Id)).ToDictionaryAsync(v => v.Id, ct);
        var itemIds = links.Select(l => l.ItemId).Distinct().ToArray();
        var items = await s.Inventory.Items.AsNoTracking().Where(i => itemIds.Contains(i.Id)).ToDictionaryAsync(i => i.Id, ct);
        return links.Select(l => new SupplierItemInfo(l.VendorId, l.ItemId, vendors[l.VendorId].Number,
            vendors[l.VendorId].Name, vendors[l.VendorId].IsActive, l.LeadTimeDays, l.Version,
            l.UnitPrice, l.VendorItemNumber, l.IsPreferred, items[l.ItemId].Number, items[l.ItemId].Name, items[l.ItemId].StockingUnit)).ToArray();
    }, ct);

    /// <summary>Audited supplier catalog upsert. Guid.Empty is the expected version for a new link.</summary>
    public Task<SupplierItem> SetSupplierItem(Guid vendorId, Guid itemId, int leadTimeDays,
        decimal unitPrice, string vendorItemNumber, bool isPreferred = false, Guid? expectedVersion = null,
        CancellationToken ct = default) => Run(async s =>
    {
        var rows = await new SupplierItemSetup(timeProvider, currentActor, authorizer)
            .Apply(s.Vendors, s.Inventory, s.Purchasing,
                [new(vendorId, itemId, leadTimeDays, unitPrice, vendorItemNumber, isPreferred, expectedVersion)], ct);
        return rows[0];
    }, ct);
}
