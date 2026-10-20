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
        var selected = lines.OrderBy(l => l.OrderLineId).ThenBy(l => l.LocationId).ToArray();
        if (selected.Select(l => (l.OrderLineId,l.LocationId)).Distinct().Count() != selected.Length)
            throw new ArgumentException("Select each order-line/location pair once.");
        return selected;
    }
    private async Task<ReceivingFacts> EvaluateReceiving(PurchasingSession s, PurchaseOrder order, ReceivingSelection[] selected, DateOnly date, CancellationToken ct, bool inspection = false)
    {
        var lines = order.Lines.ToDictionary(l => l.Id);
        foreach (var line in selected)
        {
            if (inspection)
            {
                if (lines.TryGetValue(line.OrderLineId, out var ol) && !await authorizer.IsAllowed("Receipt", ol.ItemId, ct)
                    || !await authorizer.IsAllowed("Receipt", line.LocationId, ct))
                    return new(Denied("ReceivePurchaseOrder"), 0);
            }
            else
            {
                if (lines.TryGetValue(line.OrderLineId, out var ol)) await Require("Receipt", ol.ItemId, ct);
                await Require("Receipt", line.LocationId, ct);
            }
        }
        var received = await s.Purchasing.ReceiptLines.Where(l => s.Purchasing.Receipts.Any(r => r.Id == l.PurchaseReceiptId && r.PurchaseOrderId == order.Id)).ToListAsync(ct);
        var locationIds = selected.Select(l => l.LocationId).Distinct().ToArray();
        var active = await s.Locations.Locations.CountAsync(l => locationIds.Contains(l.Id) && l.IsActive, ct);
        var valid = selected.Length > 0 && selected.All(l => QuantityValid(l.Quantity) && lines.ContainsKey(l.OrderLineId))
            && selected.GroupBy(l => l.OrderLineId).All(g => g.Sum(l => l.Quantity) <= lines[g.Key].Quantity - received.Where(l => l.PurchaseOrderLineId == g.Key).Sum(l => l.Quantity));
        var total = valid ? selected.Sum(l => decimal.Round(checked(l.Quantity * lines[l.OrderLineId].UnitCost),2,MidpointRounding.AwayFromZero)) : 0;
        var accountsReady = await AccountsValid(s, ct, inspection);
        var credit = order.Status == PurchaseOrderStatus.Accepted && valid && active == locationIds.Length
            && date != default && date >= order.OrderDate && MoneyValid(total) && accountsReady
            ? await Credit(s, order, ct, date) : null;
        return new(Evaluate("ReceivePurchaseOrder", ("state", order.Status == PurchaseOrderStatus.Accepted),
            ("quantity", valid), ("locations", active == locationIds.Length), ("date", date != default && date >= order.OrderDate),
            ("value", MoneyValid(total)), ("accounts", accountsReady),
            ("credit", credit?.ReleaseAllowed ?? false)), total);
    }

    public Task<PurchaseReceipt> ReceivePurchaseOrder(Guid receiptId, Guid orderId, DateOnly accountingDate,
        IReadOnlyList<ReceivingSelection> lines, CancellationToken ct = default)
    {
        var selected = Selection(lines); // Snapshot caller-owned collections before the first await/retry.
        return Run(async s =>
        {
            const string verb = "ReceivePurchaseOrder";
            await Require(verb, orderId, ct);
            var order = await Order(s, orderId, ct);
            foreach (var line in selected)
            {
                if (order.Lines.SingleOrDefault(l => l.Id == line.OrderLineId) is { } ol) await Require("Receipt", ol.ItemId, ct);
                await Require("Receipt", line.LocationId, ct);
            }
            var request = Request(new { accountingDate, Lines = selected.Select(l => new { l.OrderLineId, l.LocationId, Quantity = Decimal(l.Quantity) }).ToArray() });
            if (await PreviousPurchase(s, receiptId, orderId, verb, request, ct) is not null)
                return await s.Purchasing.Receipts.Include(r => r.Lines).SingleAsync(r => r.Id == receiptId, ct);
            await FenceCredit(s, order.VendorId, ct);
            var facts = await EvaluateReceiving(s, order, selected, accountingDate, ct);
            var evaluation = Ready(facts.Evaluation);
            var journal = await Journal(s, "purchasing.receipts", receiptId, accountingDate, $"Purchase receipt for {order.Number}", facts.Total, accounts.Inventory, accounts.ReceivedNotInvoiced, ct);
            var receipt = new PurchaseReceipt(receiptId, orderId, accountingDate, journal.Id);
            var stock = new StockOperations(dataSource, currentActor, timeProvider, authorizer);
            // Match the standalone Stock lock order across multi-item commands to avoid lock inversions.
            foreach (var selection in selected.OrderBy(l => order.Lines.Single(ol => ol.Id == l.OrderLineId).ItemId).ThenBy(l => l.LocationId))
            {
                var line = order.Lines.Single(l => l.Id == selection.OrderLineId);
                var movement = await stock.PostInTransaction(new StockRequest(Guid.NewGuid(), StockMovementKind.Receipt,
                    line.ItemId, null, selection.LocationId, selection.Quantity, accountingDate, $"Purchase receipt {receiptId}"),
                    s.Inventory, s.Locations, s.Stock, ct);
                var item = await s.Inventory.Items.SingleAsync(i => i.Id == line.ItemId, ct);
                receipt.AddLine(line.Id, line.ItemId, selection.LocationId, movement.Id, item.Name, movement.StockingUnit, selection.Quantity, line.UnitCost);
            }
            s.Purchasing.Add(receipt);
            await RecordPurchase(s, receiptId, order, verb, request, order.Status, evaluation,
                new { Credit = await Credit(s, order, ct, accountingDate), receipt.Id, receipt.JournalEntryId, receipt.Total, Lines = receipt.Lines.Select(l => new { l.Id, l.PurchaseOrderLineId, l.StockMovementId, l.ItemId, l.LocationId, l.Description, l.StockingUnit, l.Quantity, l.UnitCost, l.Amount }).ToArray() }, ct);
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
                (await EvaluateReceiving(s,order,selected,accountingDate,ct,inspection: true)).Evaluation);
        }, ct);
    }
}
