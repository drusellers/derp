using DERP.Abstractions;
using DERP.Purchasing;
using Microsoft.EntityFrameworkCore;

namespace DERP.ProcureToPay;

public sealed partial class PurchasingAccounting
{
    private static DecisionGraph ScheduleGraph => new("SchedulePurchaseOrderLine", 1, "permitted",
        [new("permitted", "Actor may schedule this order and location?", "state", "denied"),
         new("state", "Purchase order is draft or accepted?", "line", "blocked"),
         new("line", "Line belongs to this purchase order?", "schedule", "blocked"),
         new("schedule", "Receiving location is active and expected date is on or after order date?", "scheduled", "blocked")],
        [new("scheduled", "Schedule delivery"), new("blocked", "Scheduling blocked"), new("denied", "Scheduling denied")]);

    public Task<PurchaseOperation> SchedulePurchaseOrderLine(Guid commandId, Guid orderId, Guid lineId, Guid locationId,
        DateOnly expectedDate, CancellationToken ct = default) => Run(async s =>
    {
        const string verb = "SchedulePurchaseOrderLine";
        await Require(verb, orderId, ct);
        await Require(verb, locationId, ct);
        var order = await Order(s, orderId, ct);
        var request = Request(new { lineId, locationId, expectedDate });
        if (await PreviousPurchase(s, commandId, orderId, verb, request, ct) is { } prior) return prior;
        var evaluation = Ready(await EvaluatePurchaseSchedule(s, order, lineId, locationId, expectedDate, true, ct));
        var schedule = await s.Purchasing.LineSchedules.SingleOrDefaultAsync(l => l.Id == lineId, ct);
        if (schedule is null) s.Purchasing.Add(new PurchaseLineSchedule(lineId, locationId, expectedDate));
        else schedule.Reschedule(locationId, expectedDate);
        return await RecordPurchase(s, commandId, order, verb, request, order.Status, evaluation,
            new { lineId, locationId, expectedDate }, ct);
    }, ct);

    private static async Task<DecisionEvaluation> EvaluatePurchaseSchedule(PurchasingSession s, PurchaseOrder order,
        Guid lineId, Guid locationId, DateOnly expectedDate, bool permitted, CancellationToken ct)
    {
        if (!permitted) return ScheduleGraph.Evaluate(_ => false);
        var valid = expectedDate != default && expectedDate >= order.OrderDate
            && await s.Locations.Locations.AnyAsync(l => l.Id == locationId && l.IsActive, ct);
        return ScheduleGraph.Evaluate(id => id switch
        {
            "permitted" => permitted, "state" => order.Status is PurchaseOrderStatus.Draft or PurchaseOrderStatus.Accepted,
            "line" => order.Lines.Any(l => l.Id == lineId), "schedule" => valid,
            _ => throw new InvalidOperationException("Unknown scheduling decision.")
        });
    }

    public Task<OperationPreview> ExplainPurchaseOrderLineSchedule(Guid orderId, Guid lineId, Guid locationId,
        DateOnly expectedDate, CancellationToken ct = default) => Run(async s =>
    {
        await Require("ReadPurchaseOrder", orderId, ct);
        var order = await InspectOrder(s, orderId, ct);
        var permitted = await authorizer.IsAllowed("SchedulePurchaseOrderLine", orderId, ct)
            && await authorizer.IsAllowed("SchedulePurchaseOrderLine", locationId, ct);
        return Preview(orderId, order.Version, "SchedulePurchaseOrderLine",
            await EvaluatePurchaseSchedule(s, order, lineId, locationId, expectedDate, permitted, ct));
    }, ct);

    /// <summary>Audited master-data upsert. Lead time is calendar days, not a business-day calendar.</summary>
    public Task<SupplierItem> SetSupplierItem(Guid vendorId, Guid itemId, int leadTimeDays, CancellationToken ct = default) => Run(async s =>
    {
        await Require("SetSupplierItem", vendorId, ct);
        await Require("SetSupplierItem", itemId, ct);
        if (!await s.Vendors.Vendors.AnyAsync(v => v.Id == vendorId && v.IsActive, ct)
            || !await s.Inventory.Items.AnyAsync(i => i.Id == itemId, ct))
            throw new InvalidOperationException("An active vendor and existing item are required.");
        var row = await s.Purchasing.SupplierItems.SingleOrDefaultAsync(l => l.VendorId == vendorId && l.ItemId == itemId, ct);
        if (row is null) { row = new SupplierItem(vendorId, itemId, leadTimeDays); s.Purchasing.Add(row); }
        else row.SetLeadTime(leadTimeDays);
        await s.Purchasing.SaveChangesAsync(ct);
        return row;
    }, ct);
}
