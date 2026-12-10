using DERP.Abstractions;
using DERP.Purchasing;

namespace DERP.Web.Pages;

/// <summary>Advisory form availability, not permission or command validation.</summary>
public sealed record OperationAvailability(bool Available, string Summary, OperationPreview? Preview = null);

public static class PurchaseOrderActions
{
    public static string? Verb(string action) => action switch
    {
        "Submit" => "SubmitPurchaseOrder",
        "Revise" => "RevisePurchaseOrder",
        "Cancel" => "CancelPurchaseOrder",
        "Close" => "ClosePurchaseOrder",
        _ => null
    };

    public static OperationAvailability Describe(string action, PurchaseOrderStatus status, bool hasLines,
        bool hasOutstandingGoods, bool hasUnreservedReceipts, bool releaseAllowed, bool hasPayments,
        OperationPreview? preview)
    {
        if (preview is not null)
        {
            var allowed = preview.Evaluation.Outcome is "submitted" or "accepted" or "returned" or "withdrawn" or "revised" or "cancelled" or "closed";
            var reason = allowed ? "Current checks allow this action. Execution rechecks the rules."
                : preview.Evaluation.Outcome == "denied" ? "You do not have permission to perform this action."
                : preview.Evaluation.Steps.FirstOrDefault(s => s.State == DecisionState.Failed)?.Id switch
                {
                    "draft" => "Only draft purchase orders can be submitted.",
                    "state" when action == "Revise" => "Only rejected purchase orders can be revised.",
                    "state" when action == "Close" => "Only accepted purchase orders can be closed.",
                    "state" => "This purchase order status does not allow cancellation.",
                    "documents" => "Existing receipts or active invoices prevent cancellation.",
                    "received" => "Receive all ordered quantities before closing.",
                    "billed" => "Invoice all received quantities and post draft invoices before closing.",
                    _ => "A current business check blocks this action. Review the decision details."
                };
            return new(allowed, reason, preview);
        }
        // Do not infer selection/date/amount failures from a preview with missing inputs.
        // Only rule out forms using known document-level facts.
        if (status is PurchaseOrderStatus.Closed or PurchaseOrderStatus.Cancelled)
            return new(false, "This purchase order is " + status.ToString().ToLowerInvariant() + ". No further order actions are available.");
        if (action == "ChangeLine")
            return new(status == PurchaseOrderStatus.Draft && hasLines,
                status != PurchaseOrderStatus.Draft ? "Only draft purchase orders can be edited."
                : !hasLines ? "Add a draft line before changing it." : "Choose a line and enter the agreed quantity and cost.");
        if (action == "AssignPayment" && status == PurchaseOrderStatus.PendingApproval)
            return new(hasPayments, hasPayments ? "Choose an unassigned posted payment for this vendor." : "Record and post a vendor payment before assigning it.");
        if (action is "Schedule" or "PreviewSchedule" or "AssignPayment")
        {
            if (status is not (PurchaseOrderStatus.Draft or PurchaseOrderStatus.Accepted))
                return new(false, "Revise this rejected purchase order before scheduling or assigning payment.");
            if (action == "AssignPayment")
                return new(hasPayments, hasPayments ? "Choose an unassigned posted payment for this vendor."
                    : "Record and post a vendor payment before assigning it.");
            return new(hasLines, hasLines ? "Choose a line, receiving warehouse and expected date."
                : "Add a draft line before scheduling.");
        }
        if (status != PurchaseOrderStatus.Accepted)
            return new(false, "Accept this purchase order before receiving goods or preparing a vendor invoice.");
        if (action == "Receive")
            return new(hasOutstandingGoods && releaseAllowed, !hasOutstandingGoods ? "All ordered quantities have been received."
                : !releaseAllowed ? "Resolve the funding or credit hold before receiving goods."
                : "Enter the quantity physically received, warehouse and accounting date.");
        if (action == "PrepareInvoice")
            return new(hasUnreservedReceipts, hasUnreservedReceipts ? "Enter the vendor invoice number and dates for the remaining received quantities."
                : "Receive goods first. Quantities already reserved for an invoice cannot be billed again.");
        return new(false, "Availability is not known. Review the current checks.");
    }
}
