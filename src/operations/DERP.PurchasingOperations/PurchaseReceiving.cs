using DERP.Abstractions;
using DERP.Purchasing;
using DERP.Stock;
using Microsoft.EntityFrameworkCore;

namespace DERP.ProcureToPay;

public sealed partial class PurchasingAccounting
{
    private sealed record ReceivingFacts(DecisionEvaluation Evaluation, decimal Total);
    private static ReceivingSelection[] Selection(IReadOnlyList<ReceivingSelection> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        var selected = lines.OrderBy(l => l.OrderLineId).ThenBy(l => l.BinId).ToArray();
        if (selected.Select(l => (l.OrderLineId, l.BinId)).Distinct().Count() != selected.Length)
            throw new ArgumentException("Select each order-line/bin pair once.");
        return selected;
    }

    private async Task<bool> ReceivingPermission(PurchasingSession s, PurchaseOrder order, ReceivingSelection[] selected,
        bool inspection, CancellationToken ct)
    {
        var permitted = true;
        foreach (var selection in selected)
        {
            if (order.Lines.SingleOrDefault(l => l.Id == selection.OrderLineId) is { } line)
                permitted &= await authorizer.IsAllowed("Receipt", line.ItemId, ct);
            permitted &= await authorizer.IsAllowed("Receipt", selection.BinId, ct);
        }
        var binIds = selected.Select(l => l.BinId).ToArray();
        foreach (var id in await s.Warehouses.Bins.Where(b => binIds.Contains(b.Id)).Select(b => b.WarehouseId).Distinct().ToListAsync(ct))
            permitted &= await authorizer.IsAllowed("Receipt", id, ct);
        if (!permitted && !inspection) throw new UnauthorizedAccessException("Receipt permission denied.");
        return permitted;
    }

    private async Task<ReceivingFacts> EvaluateReceiving(PurchasingSession s, PurchaseOrder order, ReceivingSelection[] selected,
        DateOnly date, CancellationToken ct, bool inspection = false)
    {
        if (!await ReceivingPermission(s, order, selected, inspection, ct)) return new(Denied("ReceivePurchaseOrder"), 0);
        var lines = order.Lines.ToDictionary(l => l.Id);
        var received = await s.Purchasing.ReceiptLines.Where(l => s.Purchasing.Receipts.Any(r => r.Id == l.PurchaseReceiptId && r.PurchaseOrderId == order.Id)).ToListAsync(ct);
        var binIds = selected.Select(l => l.BinId).Distinct().ToArray();
        var bins = await s.Warehouses.Bins.Where(b => binIds.Contains(b.Id)).ToDictionaryAsync(b => b.Id, ct);
        var warehouseIds = bins.Values.Select(b => b.WarehouseId).Distinct().ToArray();
        var warehouses = await s.Warehouses.Warehouses.Where(w => warehouseIds.Contains(w.Id)).ToDictionaryAsync(w => w.Id, ct);
        var active = bins.Count == binIds.Length && bins.Values.All(b => b.IsActive && warehouses[b.WarehouseId].IsActive);
        var valid = selected.Length > 0 && selected.All(l => l.BinId != Guid.Empty && QuantityValid(l.Quantity) && lines.ContainsKey(l.OrderLineId))
            && selected.GroupBy(l => l.OrderLineId).All(g => g.Sum(l => l.Quantity)
                <= lines[g.Key].Quantity - received.Where(l => l.PurchaseOrderLineId == g.Key).Sum(l => l.Quantity));
        var lineIds = selected.Select(l => l.OrderLineId).Distinct().ToArray();
        var schedules = await s.Purchasing.LineSchedules.Where(l => lineIds.Contains(l.Id)).ToDictionaryAsync(l => l.Id, ct);
        var scheduled = valid && selected.All(l => bins.TryGetValue(l.BinId, out var bin)
            && schedules.TryGetValue(l.OrderLineId, out var schedule) && schedule.WarehouseId == bin.WarehouseId);
        // Extend once per commercial PO line, not once per physical bin (which changes penny rounding).
        var total = valid ? selected.GroupBy(l => l.OrderLineId).Sum(g =>
            decimal.Round(checked(g.Sum(l => l.Quantity) * lines[g.Key].UnitCost), 2, MidpointRounding.AwayFromZero)) : 0;
        var accountsReady = await AccountsValid(s, ct, inspection);
        var credit = order.Status == PurchaseOrderStatus.Accepted && valid && active && scheduled
            && date != default && date >= order.OrderDate && MoneyValid(total) && accountsReady
            ? await Credit(s, order, ct, date) : null;
        return new(Evaluate("ReceivePurchaseOrder", ("state", order.Status == PurchaseOrderStatus.Accepted),
            ("quantity", valid), ("warehouses", active), ("schedule", scheduled), ("date", date != default && date >= order.OrderDate),
            ("value", MoneyValid(total)), ("accounts", accountsReady), ("credit", credit?.ReleaseAllowed ?? false)), total);
    }

    public Task<PurchaseReceipt> ReceivePurchaseOrder(Guid receiptId, Guid orderId, DateOnly accountingDate,
        IReadOnlyList<ReceivingSelection> lines, CancellationToken ct = default)
    {
        var selected = Selection(lines);
        return Run(async s =>
        {
            const string verb = "ReceivePurchaseOrder";
            await Require(verb, orderId, ct);
            if (receiptId == Guid.Empty) throw new ArgumentException("A stable receipt command UUID is required.");
            await s.Purchasing.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT pg_advisory_xact_lock(hashtextextended({receiptId.ToString()}, 0))", ct);
            var order = await Order(s, orderId, ct);
            await ReceivingPermission(s, order, selected, false, ct);
            var request = Request(new { accountingDate, Lines = selected.Select(l => new { l.OrderLineId, l.BinId, Quantity = Decimal(l.Quantity) }).ToArray() });
            if (await PreviousPurchase(s, receiptId, orderId, verb, request, ct) is not null)
                return await s.Purchasing.Receipts.Include(r => r.Lines).ThenInclude(l => l.Bins).SingleAsync(r => r.Id == receiptId, ct);
            await FenceCredit(s, order.VendorId, ct);
            await StockAvailability.LockItems(s.Inventory,
                order.Lines.Where(l => selected.Any(x => x.OrderLineId == l.Id)).Select(l => l.ItemId), ct);
            var facts = await EvaluateReceiving(s, order, selected, accountingDate, ct);
            var evaluation = Ready(facts.Evaluation);
            var journal = await Journal(s, "purchasing.receipts", receiptId, accountingDate, $"Purchase receipt for {order.Number}", facts.Total, accounts.Inventory, accounts.ReceivedNotInvoiced, ct);
            var receipt = new PurchaseReceipt(receiptId, orderId, accountingDate, journal.Id);
            var stock = new StockOperations(dataSource, currentActor, timeProvider, authorizer, eventPublishers);
            foreach (var group in selected.GroupBy(l => l.OrderLineId)
                .OrderBy(g => order.Lines.Single(l => l.Id == g.Key).ItemId).ThenBy(g => g.Key))
            {
                var line = order.Lines.Single(l => l.Id == group.Key);
                var item = await s.Inventory.Items.SingleAsync(i => i.Id == line.ItemId, ct);
                var schedule = await s.Purchasing.LineSchedules.SingleAsync(l => l.Id == line.Id, ct);
                var receiptLine = receipt.AddLine(line.Id, line.ItemId, schedule.WarehouseId, item.Name,
                    item.StockingUnit, group.Sum(l => l.Quantity), line.UnitCost);
                foreach (var selection in group.OrderBy(l => l.BinId))
                {
                    var movement = await stock.PostInTransaction(new StockRequest(Guid.NewGuid(), StockMovementKind.Receipt,
                        line.ItemId, null, selection.BinId, selection.Quantity, accountingDate, $"Purchase receipt {receiptId}"),
                        s.Inventory, s.Warehouses, s.Stock, ct, new(receiptId, [new("pms.purchasing.order", orderId), new("pms.purchasing.receipt", receiptId)]));
                    var bin = await s.Warehouses.Bins.SingleAsync(b => b.Id == selection.BinId, ct);
                    var warehouse = await s.Warehouses.Warehouses.SingleAsync(w => w.Id == bin.WarehouseId, ct);
                    receiptLine.AddBin(bin.Id, movement.Id, selection.Quantity, warehouse.Code, bin.Code, bin.Name);
                }
            }
            s.Purchasing.Add(receipt);
            await RecordPurchase(s, receiptId, order, verb, request, order.Status, evaluation,
                new { Credit = await Credit(s, order, ct, accountingDate), receipt.Id, receipt.JournalEntryId, receipt.Total,
                    Lines = receipt.Lines.Select(l => new { l.Id, l.PurchaseOrderLineId, l.ItemId, l.WarehouseId, l.Description,
                        l.StockingUnit, l.Quantity, l.UnitCost, l.Amount, Bins = l.Bins.Select(b => new
                        { b.BinId, b.StockMovementId, b.Quantity, b.WarehouseCode, b.BinCode, b.BinName }) }).ToArray() }, ct);
            return receipt;
        }, ct, receiving: true);
    }

    public Task<OperationPreview> ExplainReceiving(Guid orderId, DateOnly accountingDate, IReadOnlyList<ReceivingSelection> lines, CancellationToken ct = default)
    {
        var selected = Selection(lines);
        return Run(async s =>
        {
            const string verb = "ReceivePurchaseOrder";
            var denied = await PreviewPermission("ReadPurchaseOrder", verb, orderId, ct);
            var order = await InspectOrder(s, orderId, ct);
            return Preview(orderId, order.Version, verb, denied ??
                (await EvaluateReceiving(s, order, selected, accountingDate, ct, inspection: true)).Evaluation);
        }, ct);
    }
}
