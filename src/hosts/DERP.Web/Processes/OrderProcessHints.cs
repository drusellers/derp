using DERP.OrderToCash;
using DERP.ProcureToPay;
using DERP.PaymentTerms;
using DERP.Purchasing;
using DERP.Sales;
using DERP.Web.Pages;

namespace DERP.Web.Processes;

/// <summary>Pure educational suggestions from already authorized facts. Never executes or approves commands.</summary>
public static class OrderProcessHints
{
    public static WorkflowHint Sales(SalesOrder order, OrderFlow flow, OrderFulfillment fulfillment,
        CreditCheck credit, bool deliverySaved, string? suggestedFinance)
    {
        if (order.Status == OrderStatus.PendingApproval)
            return new("Review the submitted order", "Approval is a separate decision. Review the agreed content above, then approve or return it for changes.", "./Details", order.Id, Fragment: "order-approval");
        if (order.Status == OrderStatus.Cancelled)
            return new("This order is cancelled", "Keep it as history. Create a new draft if the sale is still needed; cancellation is not an undo of posted stock or accounting.");
        if (order.Status == OrderStatus.Closed)
            return new("Order processing is complete", "Shipping and billing are complete. Review related invoices for any open balances: closing an order does not settle customer debt.");
        if (order.Status == OrderStatus.Rejected)
            return new("Read the rejection, then revise", "Inspect the decision trace and correct the cause. Revise returns this order to draft; it does not accept it.", "./Details", order.Id, "Revise");
        if (order.Status == OrderStatus.Draft)
        {
            if (order.Lines.Count == 0)
                return new("Add the first agreed line", "Use Add a draft line beneath the lines table. An order needs an item, agreed quantity and price before it can be submitted.");
            if (!deliverySaved)
                return new("Set delivery addresses and freight", "Choose the ship-to and optional bill-to, then enter the freight charged to the customer, including zero.", "./Details", order.Id, Fragment: "order-delivery");
            if (order.TaxRequired && order.CurrentTaxCalculationId is null)
                return new("Review delivery and calculate required tax", "Submission needs current tax when tax is required. Set the delivery addresses and freight, then calculate tax after the last line change.", "./Details", order.Id, Fragment: "order-delivery");
            return new("Review the draft, then submit", "Review Payment and terms after finishing the lines, delivery charges and tax. Submission freezes the agreed content for explicit approval; it does not ship goods, create a bill or collect cash.", "./Details", order.Id, "Submit");
        }
        if (fulfillment.Progress == "FullyShipped" && flow.Billing == "FullyInvoiced")
            return new("Consider closing the order", "All quantities are shipped and billed. Closing finishes order processing; customer payment is tracked separately on the invoices.", "./Details", order.Id, "Close");
        if (fulfillment.Lines.Any(line => line.Remaining > 0))
        {
            if (credit.Prepay && !credit.ReleaseAllowed)
                return new("Fund the PREPAY order before shipping",
                    "Record, review, post and assign cash in the accounting panel on this page. Assignment earmarks cash; invoice settlement remains separate.",
                    "./Details", order.Id, Finance: suggestedFinance, Fragment: "order-workspace");
            if (!credit.ReleaseAllowed)
                return new("Review the credit hold before shipping", "Current exposure exceeds the credit limit. Review customer credit and posted receipts; selecting Ship is not permission to bypass release rules.");
            if (fulfillment.Lines.Any(line => line.Remaining > 0 && line.Schedule is null))
                return new("Plan the remaining shipment", "Set a need date and warehouse for each outstanding line. A schedule is planning information, not a stock reservation or shipment.", "./Details", order.Id, "Schedule");
            return new("Ship the remaining quantities when stock is available", "Shipping reduces stock. Billing is separate: quantities can also be invoiced while fulfillment continues, subject to the graph.", "./Details", order.Id, "Ship");
        }
        if (flow.Invoices.FirstOrDefault(invoice => invoice.Status == DERP.Receivables.DocumentStatus.Draft) is { } draft)
            return new("Review the prepared invoice", "A draft reserves billable quantities but is not a posted receivable. Review it and post when correct, or cancel it to release the quantities.", "./Details", order.Id, Finance: "PostInvoice", Fragment: "order-workspace");
        return new("Prepare the remaining bill", "Shipment is complete, but billing is not. Prepare remaining invoice creates a draft; posting it is a separate step.", "./Details", order.Id, "PrepareInvoice");
    }

    public static WorkflowHint Purchasing(PurchaseOrder order, PurchaseFlow flow, IReadOnlyList<PurchaseLineSchedule> schedules,
        CreditCheck credit, string? selectedOperation, string? suggestedFinance)
    {
        if (order.Status == PurchaseOrderStatus.PendingApproval)
            return new("Review the submitted order", "Approval is a separate decision. Review the agreed content above, then approve or return it for changes.", "./Details", order.Id, Fragment: "order-approval");
        if (order.Status == PurchaseOrderStatus.Cancelled)
            return new("This purchase order is cancelled", "Keep it as history. Create a new draft if the purchase is still needed; cancellation cannot reverse posted receipts or invoices.");
        if (order.Status == PurchaseOrderStatus.Closed)
            return new("Purchasing is complete for this order", "Receiving and invoicing are complete. Vendor invoices may still have open balances; closing the order does not pay the vendor.");
        if (order.Status == PurchaseOrderStatus.Rejected)
            return new("Read the rejection, then revise", "Inspect the decision trace, revise the order to draft and correct the cause. Revising is not acceptance.", "./Details", order.Id, "Revise");
        if (order.Status == PurchaseOrderStatus.Draft)
            return order.Lines.Count == 0
                ? new("Add the first agreed purchase line", "Use Add a draft line beneath the lines table. Enter the vendor’s agreed quantity and unit cost; the item’s selling price is not a purchase cost.")
                : new("Review the draft, then submit", "Submission evaluates the vendor, lines and credit rules. It does not receive goods, create an invoice or send payment.", "./Details", order.Id, "Submit");
        if (flow.Receiving == "FullyReceived" && flow.Billing == "FullyInvoiced")
            return new("Consider closing the purchase order", "All quantities are received and invoiced. Closing completes purchasing, but payment application remains separate.", "./Details", order.Id, "Close");
        if (flow.Lines.Any(line => line.Received < line.Ordered))
        {
            if (credit.Prepay && !credit.ReleaseAllowed)
                return new("Fund the PREPAY order before receiving",
                    "Record, review, post and assign cash in the accounting panel on this page. Assignment earmarks cash; invoice settlement remains separate.",
                    "./Details", order.Id, selectedOperation, Finance: suggestedFinance, Fragment: "order-workspace");
            if (!credit.ReleaseAllowed)
                return new("Review the credit hold before receiving", "Current exposure exceeds the vendor credit limit. Review the financial setup and posted payments; a suggested action cannot bypass release rules.");
            if (flow.Lines.Any(line => line.Received < line.Ordered && !schedules.Any(schedule => schedule.PurchaseOrderLineId == line.OrderLineId)))
                return new("Plan the remaining receipt", "Set the expected date and warehouse for outstanding lines. A schedule neither adds stock nor posts a receipt-accrual journal.", "./Details", order.Id, "Schedule");
            return new("Receive goods when they arrive", "Receiving adds stock and receipt accrual. Already received quantities can be invoiced while other quantities are still due.", "./Details", order.Id, "Receive");
        }
        if (flow.Invoices.FirstOrDefault(link => link.Invoice.Status == DERP.Payables.DocumentStatus.Draft) is { } draft)
            return new("Review the matched vendor invoice", "The draft reserves received quantities. Post it when correct to move receipt accrual into accounts payable; payment is a separate step.", "./Details", order.Id, Finance: "PostInvoice", Fragment: "order-workspace");
        return new("Receive the vendor’s invoice", "Goods are received but not fully invoiced. Prepare a draft matched to the remaining received quantities, then review and post it.", "./Details", order.Id, "PrepareInvoice");
    }
}
