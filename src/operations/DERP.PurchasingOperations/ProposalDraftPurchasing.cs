using DERP.Data;
using DERP.Purchasing;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DERP.ProcureToPay;

internal sealed record ProposalDraftLine(Guid ItemId, Guid WarehouseId, DateOnly NeedDate, decimal Quantity, decimal UnitCost);

public sealed partial class PurchasingAccounting
{
    // Only Planning may join this boundary to its own transaction. No independently committed CRUD steps.
    internal async Task<PurchaseOrder> CreateProposalDraftInTransaction(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid orderId, Guid vendorId, DateOnly date, IReadOnlyList<ProposalDraftLine> lines, object evidence, CancellationToken ct)
    {
        await Require("CreatePurchaseOrder", vendorId, ct);
        await Require("AddPurchaseOrderLine", orderId, ct);
        await Require("SchedulePurchaseOrderLine", orderId, ct);
        await using var s = await PurchasingSession.Attach(connection, transaction,
            new AuditingSaveChangesInterceptor(timeProvider, currentActor), ct);
        var evaluation = Ready(Evaluate("CreatePurchaseOrder",
            ("vendor", await s.Vendors.Vendors.AnyAsync(v => v.Id == vendorId && v.IsActive, ct)), ("date", date != default)));
        if (lines.Count == 0) throw new ArgumentException("At least one proposal line is required.");
        var order = new PurchaseOrder(vendorId, date) { Id = orderId };
        var itemIds = lines.Select(l => l.ItemId).Distinct().ToArray();
        var suppliers = await s.Purchasing.SupplierItems.Where(l => l.VendorId == vendorId && itemIds.Contains(l.ItemId))
            .ToDictionaryAsync(l => l.ItemId, ct);
        if (suppliers.Count != itemIds.Length) throw new InvalidOperationException("Every proposal item must be linked to the selected vendor.");
        foreach (var selected in lines)
        {
            if (!await s.Inventory.Items.AnyAsync(i => i.Id == selected.ItemId, ct)
                || !await s.Warehouses.Warehouses.AnyAsync(l => l.Id == selected.WarehouseId && l.IsActive, ct))
                throw new InvalidOperationException("Item and active receiving warehouse are required.");
            var line = order.AddLine(selected.ItemId, selected.Quantity, selected.UnitCost, suppliers[selected.ItemId].VendorItemNumber);
            s.Purchasing.LineSchedules.Add(new PurchaseLineSchedule(line.Id, selected.WarehouseId, selected.NeedDate));
        }
        s.Purchasing.Add(order);
        await RecordPurchase(s, orderId, order, "CreatePurchaseOrder", Request(new { vendorId, date, ProposalCommand = orderId }),
            order.Status, evaluation, new { Proposal = evidence,
                Suppliers = suppliers.Values.Select(l => new { l.Id, l.Version, l.UnitPrice, l.VendorItemNumber }).ToArray() }, ct);
        return order;
    }
}
