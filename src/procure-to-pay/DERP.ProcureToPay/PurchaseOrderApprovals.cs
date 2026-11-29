using DERP.Abstractions;
using DERP.Purchasing;
using Microsoft.EntityFrameworkCore;

namespace DERP.ProcureToPay;

public sealed partial class PurchasingAccounting
{
    public Task<PurchaseOperation> ApprovePurchaseOrder(Guid commandId, Guid orderId, Guid expectedVersion, Guid submissionId, CancellationToken ct = default) =>
        ReviewPurchaseOrder(commandId, orderId, expectedVersion, submissionId, "ApprovePurchaseOrder", "", ct);
    public Task<PurchaseOperation> ReturnPurchaseOrder(Guid commandId, Guid orderId, Guid expectedVersion, Guid submissionId, string reason, CancellationToken ct = default) =>
        ReviewPurchaseOrder(commandId, orderId, expectedVersion, submissionId, "ReturnPurchaseOrder", reason, ct);
    public Task<PurchaseOperation> WithdrawPurchaseOrder(Guid commandId, Guid orderId, Guid expectedVersion, Guid submissionId, CancellationToken ct = default) =>
        ReviewPurchaseOrder(commandId, orderId, expectedVersion, submissionId, "WithdrawPurchaseOrder", "", ct);

    private Task<PurchaseOperation> ReviewPurchaseOrder(Guid commandId, Guid orderId, Guid expectedVersion, Guid submissionId,
        string verb, string reason, CancellationToken ct) => Run(async s =>
    {
        await Require(verb, orderId, ct);
        reason = reason.Trim();
        if (verb == "ReturnPurchaseOrder" && (reason.Length == 0 || reason.Length > 1000))
            throw new ArgumentException("A return reason up to 1000 characters is required.");
        var request = Request(new { expectedVersion, submissionId, reason });
        if (await PreviousPurchase(s, commandId, orderId, verb, request, ct) is { } prior) return prior;
        var order = await Order(s, orderId, ct);
        var submission = await s.Purchasing.Operations.Where(o => o.PurchaseOrderId == orderId && o.Outcome == "submitted")
            .OrderByDescending(o => o.Sequence).FirstOrDefaultAsync(ct);
        if (expectedVersion == Guid.Empty || order.Version != expectedVersion || submissionId == Guid.Empty
            || submission?.Id != submissionId || order.Status != PurchaseOrderStatus.PendingApproval)
            throw new DbUpdateConcurrencyException("The pending submission changed. Reload before reviewing.");
        if (verb == "ApprovePurchaseOrder") await FenceCredit(s, order.VendorId, ct);
        var evaluation = await EvaluateOrder(s, order, verb, ct);
        var success = verb == "ApprovePurchaseOrder" ? "accepted" : verb == "ReturnPurchaseOrder" ? "returned" : "withdrawn";
        if (evaluation.Outcome != success) throw new OperationBlockedException(verb, evaluation);
        var before = order.Status;
        if (verb == "ApprovePurchaseOrder") order.Approve();
        else if (verb == "ReturnPurchaseOrder") order.ReturnForChanges();
        else order.WithdrawSubmission();
        return await RecordPurchase(s, commandId, order, verb, request, before, evaluation,
            new { submissionId, expectedVersion, reason, SubmissionVersion = submission.OrderVersion,
                Credit = verb == "ApprovePurchaseOrder" ? await Credit(s, order, ct) : null }, ct);
    }, ct);

    private static DecisionGraph ReviewOperationGraph(string verb, int? version = null)
    {
        if (version is not (null or 1)) throw new ArgumentException("Unknown review graph version.");
        if (verb == "ApprovePurchaseOrder") return PurchaseOrder.ApprovalGraph;
        var outcome = verb == "ReturnPurchaseOrder" ? "returned" : "withdrawn";
        return new(verb, 1, "permitted", Array.AsReadOnly(new DecisionNode[]
        {
            new("permitted", "Actor may perform this review action?", "state", "denied"),
            new("state", "Purchase order is pending approval?", outcome, "blocked")
        }), Array.AsReadOnly(new DecisionOutcome[]
        {
            new(outcome, outcome), new("blocked", "No pending submission; unchanged"), new("denied", "Permission denied")
        }));
    }
}
