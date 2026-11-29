using DERP.Abstractions;
using DERP.Purchasing;
using Microsoft.EntityFrameworkCore;

namespace DERP.ProcureToPay;

public sealed partial class PurchasingAccounting
{
    public Task<PurchaseOrder> CreatePurchaseOrder(Guid orderId, Guid vendorId, DateOnly date, CancellationToken ct = default) => Run(async s =>
    {
        const string verb = "CreatePurchaseOrder";
        await Require(verb, vendorId, ct);
        var request = Request(new { vendorId, date });
        if (await PreviousPurchase(s, orderId, orderId, verb, request, ct) is not null) return await Order(s, orderId, ct);
        var evaluation = Ready(Evaluate(verb, ("vendor", await s.Vendors.Vendors.AnyAsync(v => v.Id == vendorId && v.IsActive, ct)), ("date", date != default)));
        var order = new PurchaseOrder(vendorId, date) { Id = orderId };
        s.Purchasing.Add(order);
        await s.Purchasing.SaveChangesAsync(ct);
        await CaptureTerms(s, order, ct);
        await RecordPurchase(s, orderId, order, verb, request, order.Status, evaluation, new { vendorId, date }, ct);
        return order;
    }, ct);

    public Task<PurchaseOperation> AddPurchaseOrderLine(Guid commandId, Guid orderId, Guid itemId, decimal quantity, decimal? unitCost = null, CancellationToken ct = default) => Run(async s =>
    {
        const string verb = "AddPurchaseOrderLine";
        await Require(verb, orderId, ct);
        var request = Request(new { itemId, Quantity = Decimal(quantity), UnitCost = unitCost is { } value ? Decimal(value) : null });
        if (await PreviousPurchase(s, commandId, orderId, verb, request, ct) is { } previous) return previous;
        var order = await Order(s, orderId, ct);
        var facts = await LineEditFacts(s, order, verb, itemId, null, quantity, unitCost, ct);
        var evaluation = Ready(facts.Evaluation);
        var item = await s.Inventory.Items.SingleAsync(i => i.Id == itemId, ct);
        var line = order.AddLine(itemId, quantity, facts.Cost!.Value, facts.Supplier!.VendorItemNumber);
        return await RecordPurchase(s, commandId, order, verb, request, order.Status, evaluation,
            new { line.Id, item.Number, item.Name, item.StockingUnit, line.VendorItemNumber,
                UnitCost = line.UnitCost, PriceSource = unitCost is null ? "SupplierCatalog" : "BuyerOverride",
                SupplierItemId = facts.Supplier.Id, SupplierVersion = facts.Supplier.Version, CatalogPrice = facts.Supplier.UnitPrice }, ct);
    }, ct);

    public Task<PurchaseOperation> ChangePurchaseOrderLine(Guid commandId, Guid orderId, Guid lineId, decimal quantity, decimal? unitCost = null, CancellationToken ct = default) => Run(async s =>
    {
        const string verb = "ChangePurchaseOrderLine";
        await Require(verb, orderId, ct);
        var request = Request(new { lineId, Quantity = Decimal(quantity), UnitCost = unitCost is { } value ? Decimal(value) : null });
        if (await PreviousPurchase(s, commandId, orderId, verb, request, ct) is { } previous) return previous;
        var order = await Order(s, orderId, ct);
        var facts = await LineEditFacts(s, order, verb, null, lineId, quantity, unitCost, ct);
        var evaluation = Ready(facts.Evaluation);
        order.ChangeLine(lineId, quantity, facts.Cost!.Value);
        return await RecordPurchase(s, commandId, order, verb, request, order.Status, evaluation,
            new { lineId, UnitCost = facts.Cost.Value, PriceSource = unitCost is null ? "SupplierCatalog" : "BuyerOverride",
                SupplierItemId = facts.Supplier!.Id, SupplierVersion = facts.Supplier.Version,
                CatalogPrice = facts.Supplier.UnitPrice, VendorItemNumber = order.Lines.Single(l => l.Id == lineId).VendorItemNumber }, ct);
    }, ct);

    public Task<PurchaseOperation> SubmitPurchaseOrder(Guid commandId, Guid orderId, CancellationToken ct = default) => Transition(commandId, orderId, "SubmitPurchaseOrder", "", ct);
    public Task<PurchaseOperation> SubmitPurchaseOrder(Guid commandId, Guid orderId, Guid expectedVersion, CancellationToken ct = default) => Transition(commandId, orderId, "SubmitPurchaseOrder", "", ct, expectedVersion);
    public Task<PurchaseOperation> RevisePurchaseOrder(Guid commandId, Guid orderId, CancellationToken ct = default) => Transition(commandId, orderId, "RevisePurchaseOrder", "", ct);
    public Task<PurchaseOperation> RevisePurchaseOrder(Guid commandId, Guid orderId, Guid expectedVersion, CancellationToken ct = default) => Transition(commandId, orderId, "RevisePurchaseOrder", "", ct, expectedVersion);
    public Task<PurchaseOperation> CancelPurchaseOrder(Guid commandId, Guid orderId, string reason, CancellationToken ct = default) => Transition(commandId, orderId, "CancelPurchaseOrder", reason, ct);
    public Task<PurchaseOperation> CancelPurchaseOrder(Guid commandId, Guid orderId, string reason, Guid expectedVersion, CancellationToken ct = default) => Transition(commandId, orderId, "CancelPurchaseOrder", reason, ct, expectedVersion);
    public Task<PurchaseOperation> ClosePurchaseOrder(Guid commandId, Guid orderId, CancellationToken ct = default) => Transition(commandId, orderId, "ClosePurchaseOrder", "", ct);

    private Task<PurchaseOperation> Transition(Guid commandId, Guid orderId, string verb, string reason, CancellationToken ct, Guid? expectedVersion = null) => Run(async s =>
    {
        await Require(verb, orderId, ct);
        if (verb == "CancelPurchaseOrder" && (string.IsNullOrWhiteSpace(reason) || reason.Length > 1000)) throw new ArgumentException("A cancellation reason up to 1000 characters is required.");
        var request = expectedVersion is { } version ? Request(new { reason, expectedVersion = version }) : Request(new { reason });
        if (await PreviousPurchase(s, commandId, orderId, verb, request, ct) is { } previous) return previous;
        var order = await Order(s, orderId, ct);
        if (expectedVersion is { } expected && (expected == Guid.Empty || order.Version != expected))
            throw new DbUpdateConcurrencyException("This order changed. Reload before submitting.");
        if (verb == "SubmitPurchaseOrder" && order.Status == PurchaseOrderStatus.Draft)
        {
            await FenceCredit(s, order.VendorId, ct);
            await CaptureTerms(s, order, ct);
        }
        var evaluation = Ready(await EvaluateOrder(s, order, verb, ct));
        var contentVersion = order.Version;
        var before = order.Status;
        switch (verb)
        {
            case "SubmitPurchaseOrder": order.Submit(evaluation.Steps.Single(s => s.Id == "vendor").State == DecisionState.Passed, true,
                evaluation.Steps.Single(s => s.Id == "credit").State != DecisionState.Failed,
                evaluation.Steps.Single(s => s.Id == "supplier").State != DecisionState.Failed); break;
            case "RevisePurchaseOrder": order.Revise(); break;
            case "CancelPurchaseOrder": order.Cancel(); break;
            case "ClosePurchaseOrder": order.Close(); break;
        }
        var vendor = await s.Vendors.Vendors.SingleAsync(v => v.Id == order.VendorId, ct);
        return await RecordPurchase(s, commandId, order, verb, request, before, evaluation, new { SubmissionContentVersion = contentVersion, reason, vendor.Name, vendor.Number, vendor.IsActive, Credit = verb == "SubmitPurchaseOrder" && evaluation.Steps.Single(s => s.Id == "credit").State != DecisionState.NotEvaluated
                ? await Credit(s, order, ct) : null }, ct);
    }, ct);

    public Task<OperationPreview> ExplainOrder(Guid orderId, string verb, CancellationToken ct = default) => Run(async s =>
    {
        ValidateOrderVerb(verb);
        var denied = await PreviewPermission("ReadPurchaseOrder", verb, orderId, ct);
        var order = await InspectOrder(s, orderId, ct);
        return Preview(orderId, order.Version, verb, denied ?? await EvaluateOrder(s, order, verb, ct));
    }, ct);

    public Task<IReadOnlyList<OperationPreview>> OrderActions(Guid orderId, CancellationToken ct = default) =>
        Run<IReadOnlyList<OperationPreview>>(async s =>
    {
        await Require("ReadPurchaseOrder", orderId, ct);
        var order = await InspectOrder(s, orderId, ct);
        var results = new List<OperationPreview>();
        // Receiving/matching require selections/dates/numbers; their dedicated previews supply those facts.
        foreach (var verb in new[] { "SubmitPurchaseOrder", "ApprovePurchaseOrder", "ReturnPurchaseOrder", "WithdrawPurchaseOrder", "RevisePurchaseOrder", "CancelPurchaseOrder", "ClosePurchaseOrder" })
            results.Add(Preview(orderId, order.Version, verb, await authorizer.IsAllowed(verb, orderId, ct)
                ? await EvaluateOrder(s, order, verb, ct) : Denied(verb)));
        return results.AsReadOnly();
    }, ct);

    private static void ValidateOrderVerb(string verb)
    {
        if (verb is not ("SubmitPurchaseOrder" or "RevisePurchaseOrder" or "CancelPurchaseOrder" or "ClosePurchaseOrder"
            or "ApprovePurchaseOrder" or "ReturnPurchaseOrder" or "WithdrawPurchaseOrder"
            or "AddPurchaseOrderLine" or "ChangePurchaseOrderLine"))
            throw new ArgumentException("Not a PO lifecycle verb.", nameof(verb));
    }
    public Task<IReadOnlyList<PurchaseOperation>> OrderHistory(Guid orderId, CancellationToken ct = default) => Run<IReadOnlyList<PurchaseOperation>>(async s =>
    {
        await Require("ReadPurchaseOrderHistory", orderId, ct);
        var partyId = await s.Purchasing.PurchaseOrders.Where(o => o.Id == orderId).Select(o => o.VendorId).SingleAsync(ct);
        await Require("ReadVendorFinancialSettings", partyId, ct);
        return await s.Purchasing.Operations.Where(o => o.PurchaseOrderId == orderId).OrderBy(o => o.Sequence).ToListAsync(ct);
    }, ct);
    public Task<IReadOnlyList<Payables.PayablesOperation>> PayablesHistory(Guid resourceId, CancellationToken ct = default) => Run<IReadOnlyList<Payables.PayablesOperation>>(async s =>
    {
        await Require("ReadPayablesHistory", resourceId, ct);
        return await s.Payables.Operations.Where(o => o.ResourceId == resourceId).OrderBy(o => o.Sequence).ToListAsync(ct);
    }, ct);
}
