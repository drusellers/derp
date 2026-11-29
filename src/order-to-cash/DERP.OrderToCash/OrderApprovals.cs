using System.Text.Json;
using DERP.Abstractions;
using DERP.Sales;
using Microsoft.EntityFrameworkCore;

namespace DERP.OrderToCash;

public sealed partial class SalesAccounting
{
    public Task<OrderOperation> ApproveOrder(Guid commandId, Guid orderId, Guid expectedVersion, Guid submissionId, CancellationToken ct = default) =>
        ReviewOrder(commandId, orderId, expectedVersion, submissionId, "ApproveOrder", "", ct);
    public Task<OrderOperation> ReturnOrder(Guid commandId, Guid orderId, Guid expectedVersion, Guid submissionId, string reason, CancellationToken ct = default) =>
        ReviewOrder(commandId, orderId, expectedVersion, submissionId, "ReturnOrder", Reason(reason), ct);
    public Task<OrderOperation> WithdrawOrder(Guid commandId, Guid orderId, Guid expectedVersion, Guid submissionId, CancellationToken ct = default) =>
        ReviewOrder(commandId, orderId, expectedVersion, submissionId, "WithdrawOrder", "", ct);

    private Task<OrderOperation> ReviewOrder(Guid commandId, Guid orderId, Guid expectedVersion, Guid submissionId,
        string operation, string reason, CancellationToken ct) => Run(async s =>
    {
        await RequirePermission(operation, orderId, ct);
        await FenceCommand(s, commandId, ct);
        var request = JsonSerializer.Serialize(new { expectedVersion, submissionId, reason });
        if (await Previous(s, commandId, orderId, operation, request, ct) is { } prior) return prior;
        var order = await LockOrder(s, orderId, ct);
        var submission = await s.Sales.Operations.Where(o => o.SalesOrderId == orderId && o.Outcome == "submitted")
            .OrderByDescending(o => o.Sequence).FirstOrDefaultAsync(ct);
        if (expectedVersion == Guid.Empty || order.Version != expectedVersion || submissionId == Guid.Empty
            || submission?.Id != submissionId || order.Status != OrderStatus.PendingApproval)
            throw new DbUpdateConcurrencyException("The pending submission changed. Reload before reviewing.");
        if (operation == "ApproveOrder") await FenceCredit(s, order.CustomerId, ct);
        var evaluation = await EvaluateOrder(s, order, operation, true, ct);
        var success = operation == "ApproveOrder" ? "accepted" : operation == "ReturnOrder" ? "returned" : "withdrawn";
        if (evaluation.Outcome != success) throw new OperationBlockedException(operation, evaluation);
        var before = order.Status;
        if (operation == "ApproveOrder") order.Approve();
        else if (operation == "ReturnOrder") order.ReturnForChanges();
        else order.WithdrawSubmission();
        order.Version = Guid.NewGuid();
        await s.Sales.SaveChangesAsync(ct);
        return await Record(s, commandId, orderId, operation, request, before, order.Status, evaluation, ct,
            operation == "ApproveOrder" ? await Credit(s, order, ct) : null);
    }, ct);

    private static DecisionGraph ReviewOperationGraph(string operation, int? version = null)
    {
        if (version is not (null or 1)) throw new ArgumentException("Unknown review graph version.");
        if (operation == "ApproveOrder") return SalesOrder.ApprovalGraph;
        var outcome = operation == "ReturnOrder" ? "returned" : "withdrawn";
        return new(operation, 1, "permitted", Array.AsReadOnly(new DecisionNode[]
        {
            new("permitted", "Actor may perform this review action?", "state", "denied"),
            new("state", "Order is pending approval?", outcome, "blocked")
        }), Array.AsReadOnly(new DecisionOutcome[]
        {
            new(outcome, outcome), new("blocked", "No pending submission; unchanged"), new("denied", "Permission denied")
        }));
    }
}
