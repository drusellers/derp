using System.Text.Json;
using DERP.Abstractions;
using DERP.Purchasing;
using Microsoft.EntityFrameworkCore;

namespace DERP.ProcureToPay;

public sealed record PurchaseDraftLine(Guid? Id, Guid ItemId, decimal Quantity, decimal Price);

public sealed partial class PurchasingAccounting
{
    private static DecisionGraph DraftEditGraph => new("SavePurchaseOrderDraft", 1, "permitted",
        [new("permitted", "Actor may maintain this order?", "state", "denied"),
         new("state", "Order is draft?", "edited", "blocked")],
        [new("edited", "Draft saved"), new("blocked", "Only drafts can be edited"), new("denied", "Permission denied")]);

    /// <summary>One atomic editor save, with aggregate concurrency and retained command evidence.</summary>
    public Task<PurchaseOperation> SavePurchaseOrderDraft(Guid commandId, Guid orderId, Guid expectedVersion,
        DateOnly date, IReadOnlyList<PurchaseDraftLine> lines, CancellationToken ct = default) => Run(async s =>
    {
        const string verb = "SavePurchaseOrderDraft";
        await Require(verb, orderId, ct);
        
        if (lines is null || lines.Count > 100) throw new ArgumentException("An editor save supports up to 100 lines.");
        var request = Request(new { expectedVersion, date, Lines = lines });
        if (await PreviousPurchase(s, commandId, orderId, verb, request, ct) is { } previous) return previous;
        var order = await Order(s, orderId, ct);
        if (expectedVersion == Guid.Empty || order.Version != expectedVersion)
            throw new DbUpdateConcurrencyException("This order changed. Reload before saving.");
        var evaluation = DraftEditGraph.Evaluate(id => id == "permitted" || order.Status == PurchaseOrderStatus.Draft);
        if (evaluation.Outcome != "edited") throw new OperationBlockedException(verb, evaluation);
        var suppliedIds = lines.Where(l => l.Id is not null).Select(l => l.Id!.Value).ToArray();
        if (suppliedIds.Distinct().Count() != suppliedIds.Length
            || lines.Any(l => l.Id is { } id && !order.Lines.Any(o => o.Id == id && o.ItemId == l.ItemId)))
            throw new ArgumentException("Existing line identities and items must match this order.");
        var lineIds = order.Lines.Select(l => l.Id).ToArray();
        if (await s.Purchasing.LineSchedules.AnyAsync(l => lineIds.Contains(l.PurchaseOrderLineId) && l.ExpectedDate < date, ct))
            throw new ArgumentException("Order date cannot follow an existing line schedule.");
        foreach (var removed in order.Lines.Where(l => !suppliedIds.Contains(l.Id)).ToArray())
        {
            
            if (await s.Purchasing.LineSchedules.AnyAsync(l => l.PurchaseOrderLineId == removed.Id, ct))
                throw new ArgumentException("A scheduled line cannot be removed.");
            order.RemoveLine(removed.Id);
        }
        order.ChangeHeader(date);
        foreach (var line in lines)
        {
            var pricing = await LineEditFacts(s, order, line.Id is null ? "AddPurchaseOrderLine" : "ChangePurchaseOrderLine",
                line.ItemId, line.Id, line.Quantity, line.Price, ct);
            Ready(pricing.Evaluation);
            if (line.Id is { } id)
            {
                var current = order.Lines.Single(l => l.Id == id);
                if (current.Quantity != line.Quantity || current.UnitCost != line.Price)
                    order.ChangeLine(id, line.Quantity, line.Price);
            }
            else order.AddLine(line.ItemId, line.Quantity, line.Price, pricing.Supplier!.VendorItemNumber);
        }
        return await RecordPurchase(s, commandId, order, verb, request, order.Status, evaluation, new { expectedVersion, date }, ct);
    }, ct);
}
