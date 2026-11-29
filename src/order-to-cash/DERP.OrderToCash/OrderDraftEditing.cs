using System.Text.Json;
using DERP.Abstractions;
using DERP.Sales;
using Microsoft.EntityFrameworkCore;

namespace DERP.OrderToCash;

public sealed record SalesDraftLine(Guid? Id, Guid ItemId, decimal Quantity, decimal Price);

public sealed partial class SalesAccounting
{
    private static DecisionGraph DraftEditGraph => new("SaveOrderDraft", 1, "permitted",
        [new("permitted", "Actor may maintain this order?", "state", "denied"),
         new("state", "Order is draft?", "edited", "blocked")],
        [new("edited", "Draft saved"), new("blocked", "Only drafts can be edited"), new("denied", "Permission denied")]);

    /// <summary>One atomic editor save, with aggregate concurrency and retained command evidence.</summary>
    public Task<OrderOperation> SaveOrderDraft(Guid commandId, Guid orderId, Guid expectedVersion,
        DateOnly date, string? customerPurchaseOrderNumber, IReadOnlyList<SalesDraftLine> lines, CancellationToken ct = default) => Run(async s =>
    {
        const string verb = "SaveOrderDraft";
        await RequirePermission(verb, orderId, ct);
        await FenceCommand(s, commandId, ct);
        if (lines is null || lines.Count > 100) throw new ArgumentException("An editor save supports up to 100 lines.");
        var request = JsonSerializer.Serialize(new { expectedVersion, date, customerPurchaseOrderNumber, Lines = lines });
        if (await Previous(s, commandId, orderId, verb, request, ct) is { } previous) return previous;
        var order = await LockOrder(s, orderId, ct);
        if (expectedVersion == Guid.Empty || order.Version != expectedVersion)
            throw new DbUpdateConcurrencyException("This order changed. Reload before saving.");
        var evaluation = DraftEditGraph.Evaluate(id => id == "permitted" || order.Status == OrderStatus.Draft);
        if (evaluation.Outcome != "edited") throw new OperationBlockedException(verb, evaluation);
        var suppliedIds = lines.Where(l => l.Id is not null).Select(l => l.Id!.Value).ToArray();
        if (suppliedIds.Distinct().Count() != suppliedIds.Length
            || lines.Any(l => l.Id is { } id && !order.Lines.Any(o => o.Id == id && o.ItemId == l.ItemId)))
            throw new ArgumentException("Existing line identities and items must match this order.");
        var lineIds = order.Lines.Select(l => l.Id).ToArray();
        if (await s.Sales.LineSchedules.AnyAsync(l => lineIds.Contains(l.SalesOrderLineId) && l.NeedDate < date, ct))
            throw new ArgumentException("Order date cannot follow an existing line schedule.");
        foreach (var removed in order.Lines.Where(l => !suppliedIds.Contains(l.Id)).ToArray())
        {
            if (await s.Sales.Taxes.AnyAsync(t => t.SalesOrderLineId == removed.Id, ct))
                throw new ArgumentException("A line with retained tax evidence cannot be removed.");
            if (await s.Sales.LineSchedules.AnyAsync(l => l.SalesOrderLineId == removed.Id, ct))
                throw new ArgumentException("A scheduled line cannot be removed.");
            order.RemoveLine(removed.Id);
        }
        s.Sales.Charges = true; // Date changes invalidate current freight/tax while retaining their immutable evidence.
        order.ChangeHeader(date, customerPurchaseOrderNumber);
        foreach (var line in lines)
        {
            if (!LineValuesValid(line.Quantity, line.Price) || !await s.Inventory.Items.AnyAsync(i => i.Id == line.ItemId, ct))
                throw new ArgumentException("Choose an existing item and valid quantity and agreed price.");
            if (line.Id is { } id)
            {
                var current = order.Lines.Single(l => l.Id == id);
                if (current.Quantity != line.Quantity || current.UnitPrice != line.Price)
                    order.ChangeLine(id, line.Quantity, line.Price);
            }
            else order.AddLine(line.ItemId, line.Quantity, line.Price);
        }
        order.Version = Guid.NewGuid();
        await s.Sales.SaveChangesAsync(ct);
        return await Record(s, commandId, orderId, verb, request, order.Status, order.Status, evaluation, ct);
    }, ct);
}
