using DERP.OrderToCash;
using DERP.ProcureToPay;
using DERP.Sales;
using DERP.Purchasing;

namespace DERP.Accounting.Tests;

// Existing fulfillment/accounting scenarios explicitly complete both stages in their setup.
// Approval-specific tests call Submit and Approve separately.
internal static class OrderSubmissionTestSteps
{
    public static async Task<OrderOperation> SubmitAndApproveOrder(this SalesAccounting workflow, Guid commandId, Guid orderId)
    {
        var submission = await workflow.SubmitOrder(commandId, orderId);
        if (submission.Outcome != "submitted") return submission;
        return await workflow.ApproveOrder(Guid.NewGuid(), orderId, submission.OrderVersion, submission.Id);
    }
    public static async Task<PurchaseOperation> SubmitAndApprovePurchaseOrder(this PurchasingAccounting workflow, Guid commandId, Guid orderId)
    {
        var submission = await workflow.SubmitPurchaseOrder(commandId, orderId);
        return await workflow.ApprovePurchaseOrder(Guid.NewGuid(), orderId, submission.OrderVersion, submission.Id);
    }
}
