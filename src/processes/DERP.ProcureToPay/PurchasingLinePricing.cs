using DERP.Abstractions;
using DERP.Purchasing;
using Microsoft.EntityFrameworkCore;

namespace DERP.ProcureToPay;

public sealed partial class PurchasingAccounting
{
    private static DecisionGraph LineEditGraph(string verb) => new(verb, 3, "permitted",
        [new("permitted", "Actor may edit this purchase order?", "state", "denied"),
         new("state", "Purchase order is draft?", "item", "blocked"),
         new("item", "Selected item or order line exists?", "supplier", "blocked"),
         new("supplier", "Item is linked to this vendor?", "values", "blocked"),
         new("values", "Positive quantity and nonnegative agreed cost fit four decimals?", "edited", "blocked")],
        [new("edited", "Edit draft line"), new("blocked", "Preconditions not met"), new("denied", "Permission denied; unchanged")]);

    private sealed record LinePricing(DecisionEvaluation Evaluation, SupplierItem? Supplier, decimal? Cost);

    private static async Task<LinePricing> LineEditFacts(PurchasingSession s, PurchaseOrder order, string verb,
        Guid? itemId, Guid? lineId, decimal quantity, decimal? cost, CancellationToken ct)
    {
        var line = lineId is { } id ? order.Lines.SingleOrDefault(l => l.Id == id) : null;
        var selectedItem = verb == "ChangePurchaseOrderLine" ? line?.ItemId : itemId;
        var exists = selectedItem is { } item && await s.Inventory.Items.AnyAsync(i => i.Id == item, ct);
        var supplier = selectedItem is { } selected
            ? await s.Purchasing.SupplierItems.SingleOrDefaultAsync(l => l.ItemId == selected && l.VendorId == order.VendorId, ct)
            : null;
        var resolved = cost ?? supplier?.UnitPrice;
        static bool Amount(decimal value) => value >= 0 && value <= 999999999999999.9999m && decimal.Round(value, 4) == value;
        var evaluation = LineEditGraph(verb).Evaluate(id => id switch
        {
            "permitted" => true, "state" => order.Status == PurchaseOrderStatus.Draft,
            "item" => exists, "supplier" => supplier is not null,
            "values" => quantity > 0 && Amount(quantity) && resolved is { } price && Amount(price),
            _ => throw new InvalidOperationException("Unknown line pricing decision.")
        });
        return new(evaluation, supplier, resolved);
    }

    public Task<OperationPreview> ExplainPurchaseOrderLineEdit(Guid orderId, Guid? itemId, Guid? lineId,
        decimal quantity, decimal? unitCost, CancellationToken ct = default) => Run(async s =>
    {
        var verb = lineId is null ? "AddPurchaseOrderLine" : "ChangePurchaseOrderLine";
        var denied = await PreviewPermission("ReadPurchaseOrder", verb, orderId, ct);
        var order = await InspectOrder(s, orderId, ct);
        var evaluation = denied ?? (await LineEditFacts(s, order, verb, itemId, lineId, quantity, unitCost, ct)).Evaluation;
        return Preview(orderId, order.Version, verb, evaluation);
    }, ct);
}
