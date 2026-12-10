using DERP.Processes;

namespace DERP.Web.Processes;

public static class OrderProcessSteps
{
    public static IReadOnlyList<ProcessStep> Define(bool purchasing)
    {
        var workspace = purchasing ? "purchase-process" : "sales-process";
        var goods = purchasing ? "receiving" : "fulfillment";
        var cash = purchasing ? "payment" : "cash receipt";
        var steps = new List<ProcessStep>
        {
            new("entry", "Capture the order", "order", purchasing
                ? "A purchase order records agreed quantities and supplier costs. It is a commitment, not a goods receipt or vendor invoice. Source items and review the supplier before submitting."
                : "A sales order records a commercial commitment. Capture agreed lines, delivery, freight and required tax before submitting; saving a draft does not ship goods or recognize revenue.", workspace,
                ExpectedEffect: "Save or correct a draft. No stock movement or journal is created by order entry."),
            new("approval", "Submit and review approval", "order", "Submission freezes the agreed content for explicit review. Approval, rejection and revision are separate decisions; rejected orders can be corrected and submitted again.", workspace,
                ExpectedEffect: "Record the lifecycle decision and its retained business evidence. Approval alone does not move goods or cash."),
            new("schedule", "Plan the logistics", "schedule", purchasing
                ? "An expected receiving date and warehouse describe a plan, not goods received. Scheduling is optional guidance, not a new mandatory gate."
                : "A need date and warehouse describe a plan. A schedule is not an inventory reservation; availability and allocation are separate.", workspace, "Schedule", Optional: true, Repeatable: true,
                ExpectedEffect: "Save line schedules; do not change commercial quantities or post stock or accounting."),
            new("prepayment", "Understand and assign prepayment", "prepayment", "For PREPAY terms, posted cash must fund the order before release. Recording, posting, assigning and applying cash are different activities. For NetDays terms this branch does not apply.", workspace, "AssignPayment", Optional: true, Repeatable: true,
                ExpectedEffect: "Record/post cash through its normal operation, then assign it to the order. Assignment creates no new journal and is not invoice settlement.")
        };
        if (!purchasing) steps.Add(new("allocation", "Allocate stock", "goods", "Allocation protects specific available quantities for this order without moving stock. Shipping consumes grants. Partial allocations and shipments can coexist; the fulfillment workspace also supports allocate-and-ship.", "allocations", Optional: true, Repeatable: true,
            ExpectedEffect: "Retain allocation grants or releases; no physical movement or revenue posting occurs."));
        steps.AddRange([
            new("goods", purchasing ? "Receive goods" : "Fulfill and ship", "goods", purchasing
                ? "Receive actual quantities into explicit bins. Partial receipts are valid. Receipt accrual records received-not-invoiced value; it is not yet a vendor bill."
                : "The fulfillment workspace coordinates allocation and shipping and provides warehouse execution handoffs where applicable. Pick/pack requirements are enforced by business operations. Partial shipments do not imply full billing or settlement.", workspace, purchasing ? "Receive" : "Ship", Repeatable: true,
                ExpectedEffect: purchasing ? "Atomically post physical stock receipts and the inventory/received-not-invoiced accrual journal." : "Atomically record the Sales shipment, Stock issues and grant consumption. Current shipping is quantity-only; do not infer COGS."),
            new("invoice", purchasing ? "Match and post the vendor invoice" : "Prepare and post the customer invoice", "invoice", purchasing
                ? "Match received quantities at retained cost, review vendor freight/tax and post the vendor invoice. Receiving can continue while earlier receipts are invoiced."
                : "A draft invoice reserves billable quantities but is not yet a receivable. Posting recognizes the invoice and GL effects. Billing can proceed independently of outstanding fulfillment where the operation permits it.", workspace, "PrepareInvoice", Repeatable: true,
                ExpectedEffect: purchasing ? "Post the matched AP invoice and clear receipt accrual; billed freight/nonrecoverable tax follow configured expense mappings." : "Post AR and revenue, plus applicable freight and tax accounts, atomically with the invoice."),
            new("cash", purchasing ? "Record and post vendor payment" : "Record and post customer cash", "cash", $"A {cash} records money movement separately from invoice settlement. It may be posted early and remain unapplied. Only cash linked, assigned or applied to this order is counted here; unrelated partner cash is not process progress.", purchasing ? "vendor-payments" : "customer-receipts", Repeatable: true,
                ExpectedEffect: purchasing ? "Post AP debit / cash credit. No bank transmission is implied." : "Post cash debit / AR credit. Recording a draft alone has no GL effect."),
            new("apply", purchasing ? "Apply payment to invoices" : "Apply receipts to invoices", "apply", "Applications link already-posted cash to posted invoices. Partial applications and multiple invoices are valid. Closing an order does not settle its invoices; unsettled invoices remain actionable even after closure.", workspace, Repeatable: true,
                ExpectedEffect: "Retain settlement applications. No second cash movement or GL journal is created."),
            new("close", "Review order closure", "order", $"Closure finishes commercial processing after full {goods} and billing. It does not require or imply financial settlement.", workspace, "Close", Optional: true,
                ExpectedEffect: "Retain the closed lifecycle state; leave open invoice balances unchanged."),
            new("accounting", "Review documents and accounting evidence", "apply", "Inspect related invoices, cash documents and their journal references. Evidence is business-owned; selecting this lesson does not confirm reconciliation or record a completed accounting review.", "journals", Optional: true,
                ExpectedEffect: "Read retained documents and authorized journal references without changing them.")
        ]);
        return steps.AsReadOnly();
    }
}
