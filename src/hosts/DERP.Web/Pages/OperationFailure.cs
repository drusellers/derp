using DERP.Abstractions;
using DERP.Purchasing;

namespace DERP.Web.Pages;

/// <summary>Presentation recovery data keyed by operation/check IDs, never by graph question text.
/// Links navigate to forms; execution still rechecks authorization and business rules.</summary>
public sealed record RecoveryAction(string Label, string Page, Guid? Id = null, string? Operation = null,
    Guid? SourceOrderId = null, string? Fragment = null, string? Finance = null);

public sealed record OperationFailure(string Title, string Operation, IReadOnlyList<OperationFailureReason> Reasons);
public sealed record OperationFailureReason(string Code, string Message, IReadOnlyList<RecoveryAction> Actions);

public static class PurchaseOrderFailure
{
    public static OperationFailure Describe(string operation, DecisionEvaluation evaluation, Guid orderId,
        Guid vendorId, PurchaseOrderStatus status, bool prepay, bool hasPayments)
    {
        RecoveryAction Local(string label, string action) => new(label, "/ProcureToPay/Orders/Details", orderId, action, Fragment: "order-operation-title");
        RecoveryAction Vendor(string label, bool financial = false) => new(label,
            financial ? "/MasterData/Vendors/FinancialSettings" : "/MasterData/Vendors/Edit", vendorId);
        OperationFailureReason Reason(string code, string message, params RecoveryAction[] actions) => new(code, message, actions);
        OperationFailureReason State(string code)
        {
            if (operation is "SubmitPurchaseOrder" or "AddPurchaseOrderLine" or "ChangePurchaseOrderLine")
                return status == PurchaseOrderStatus.Rejected
                    ? Reason(code, "This purchase order is rejected. Revise it to draft before editing or submitting.", Local("Revise purchase order", "Revise"))
                    : Reason(code, "Only draft purchase orders can be edited or submitted. This order is " + status.ToString().ToLowerInvariant() + ".",
                        new RecoveryAction("Review purchase orders", "/ProcureToPay/Orders/Index"));
            if (operation == "RevisePurchaseOrder")
                return Reason(code, "Only rejected purchase orders can be revised. This order is " + status.ToString().ToLowerInvariant() + ".",
                    new RecoveryAction("Review purchase orders", "/ProcureToPay/Orders/Index"));
            if (status == PurchaseOrderStatus.Draft)
                return Reason(code, "Submit this draft before receiving, invoicing or closing it.", Local("Review and submit", "Submit"));
            return Reason(code, "The current purchase order status does not allow this action.",
                new RecoveryAction("Review purchase orders", "/ProcureToPay/Orders/Index"));
        }
        var reasons = evaluation.Steps.Where(s => s.State == DecisionState.Failed).Select(step =>
        {
            var code = operation + "." + step.Id;
            return step.Id switch
            {
                "permitted" => Reason(code, "You do not have permission to perform this action. Ask an administrator to review access."),
                "draft" or "state" => State(code),
                "vendor" => Reason(code, "The vendor must exist and be active for this commitment.", Vendor("Review vendor")),
                "lines" => Reason(code, "Add at least one agreed purchase line before submitting.",
                    new RecoveryAction("Add a draft line", "/ProcureToPay/Orders/Details", orderId, Fragment: "add-line-title")),
                "supplier" => Reason(code, "Each item must be linked to this vendor.",
                    new RecoveryAction("Maintain vendor items and prices", "/ProcureToPay/SupplierItems")),
                "credit" when prepay => Reason(code, "Fully fund this PREPAY order before receiving goods.",
                    new RecoveryAction("Fund this order below", "/ProcureToPay/Orders/Details", orderId, "Receive", Fragment: "order-workspace"),
                    Local(hasPayments ? "Assign a posted payment" : "Review payment assignment", "AssignPayment")),
                "credit" => Reason(code, "The vendor credit limit does not allow this commitment or release.", Vendor("Review vendor financial settings", true)),
                "received" => Reason(code, "Receive all ordered quantities before closing.", Local("Receive remaining goods", "Receive")),
                "billed" => Reason(code, "Invoice all received quantities and post draft invoices before closing.",
                    Local("Prepare remaining invoice", "PrepareInvoice"),
                    new RecoveryAction("Review related invoices", "/ProcureToPay/Orders/Details", orderId, Fragment: "related-invoices")),
                "documents" => Reason(code, "Existing receipts or active invoices prevent cancellation. Posted documents cannot be reversed by cancelling this order.",
                    new RecoveryAction("Review related invoices and receipts", "/ProcureToPay/Orders/Details", orderId, Fragment: "related-invoices")),
                "payment" => Reason(code, "Choose a posted payment for this vendor.",
                    new RecoveryAction("Record and post cash here", "/ProcureToPay/Orders/Details", orderId, Fragment: "order-workspace", Finance: "RecordCash")),
                "available" => Reason(code, "Choose a payment that is unassigned and not applied to another order.", Local("Choose another payment", "AssignPayment")),
                "values" when operation == "AssignOrderPayment" => Reason(code, "Enter a payment method label. This label does not charge a card."),
                "values" => Reason(code, "Enter a positive quantity and a nonnegative agreed cost with no more than four decimal places."),
                "item" or "line" => Reason(code, "Select an existing item or line belonging to this order."),
                "quantity" => Reason(code, operation == "PrepareVendorInvoice"
                    ? "Select received quantities that are not already reserved for an invoice."
                    : "Enter a positive quantity within the remaining ordered quantity."),
                "warehouses" => Reason(code, "Choose an active receiving warehouse.", new RecoveryAction("Review warehouses", "/Warehouse/Warehouses/Index")),
                "schedule" => Reason(code, "Choose an active receiving warehouse and an expected date on or after the order date.",
                    new RecoveryAction("Review warehouses", "/Warehouse/Warehouses/Index")),
                "date" => Reason(code, "Enter valid dates on or after the order date. The due date cannot precede the invoice date."),
                "number" => Reason(code, "Enter a vendor invoice number that is not already in use."),
                "charges" => Reason(code, "Enter nonnegative vendor freight and nonrecoverable tax with no more than two decimal places."),
                "value" => Reason(code, "The selected quantity must produce a positive value within money precision."),
                "rounding" => Reason(code, "Consolidate the remaining received quantity so the split does not strand rounding value."),
                "accounts" => Reason(code, "Configure distinct active inventory, receipt-accrual, payables and cash posting accounts before retrying.",
                    new RecoveryAction("Configure purchasing posting accounts", "/Settings/PurchasePosting")),
                _ => Reason(code, "A required business check did not pass. Review the decision details before retrying.")
            };
        }).ToArray();
        return new("Purchase order action blocked", operation, reasons);
    }
}
