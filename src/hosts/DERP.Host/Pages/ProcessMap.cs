using DERP.Processes;
using DERP.Web.Processes;

namespace DERP.Web.Pages;

// Screen position only, deliberately distinct from learning step and evaluated business completion.
public sealed record ProcessPosition(ProcessDefinition Definition, string CurrentStage)
{
    public string CurrentLabel => Definition.Stages.Single(s => s.Id == CurrentStage).Label;
}

public static class ProcessMap
{
    public static ProcessDefinition OrderToCash { get; } = Define(false);
    public static ProcessDefinition ProcureToPay { get; } = Define(true);
    public static ProcessDefinition ExpenseBills { get; } = new("expense-bills", "Vendor expense bills",
        [new("accounting", "Accounts payable", "accounting")],
        [new("bill", "Enter bill", "accounting", 0), new("invoice", "Review and post", "accounting", 1),
         new("cash", "Record and post payment", "accounting", 2), new("apply", "Apply payment", "accounting", 3)],
        [new("bill", "invoice"), new("invoice", "cash"), new("cash", "apply")],
        Description: "Learn expense coding, AP posting and vendor settlement without a purchase order.",
        Objectives: ["Distinguish a bill from a payment and a payment application."]);

    public static ProcessDefinition ReturnToRefund { get; } = new("return-to-refund", "Return to Refund",
        [new("sales", "Customer service", "sales"), new("warehouse", "Warehouse", "warehouse"), new("inventory", "Inventory"), new("accounting", "Accounting", "accounting")],
        [new("request", "Return request", "sales", 0), new("authorize", "Return authorization", "sales", 1),
         new("receive", "Return receipt", "warehouse", 2), new("inspect", "Inspection", "warehouse", 3),
         new("disposition", "Disposition", "inventory", 4), new("credit", "Customer credit", "accounting", 5),
         new("settle", "Credit application or refund", "accounting", 6)],
        [new("request", "authorize"), new("authorize", "receive"), new("receive", "inspect"), new("inspect", "disposition"),
         new("disposition", "credit"), new("authorize", "credit", "Credit without a physical return"), new("credit", "settle")],
        Description: "Learn customer merchandise returns, physical disposition, financial credit and refund as separate business concepts.",
        Objectives: ["Distinguish an RMA from a return receipt, credit memo and refund.", "Preserve original shipment/invoice lineage and prevent duplicate returns or over-crediting in business operations."],
        Steps: ReturnProcessSteps.Define(),
        OrientationNote: "Learning definition only: return authorization, receiving/disposition, credit memos and refunds are not implemented. ReturnOrder in order approval means return for correction, not merchandise return. No inventory valuation or COGS reversal is implied.");

    private static ProcessDefinition Define(bool purchasing) => new(
        purchasing ? "procure-to-pay" : "order-to-cash", purchasing ? "Procure to Pay" : "Order to Cash",
        [new("commercial", purchasing ? "Purchasing" : "Sales", purchasing ? "purchasing" : "sales"), new("warehouse", "Warehouse", "warehouse"), new("accounting", "Accounting", "accounting")],
        [new("order", purchasing ? "Purchase order" : "Order", "commercial", 0),
         new("schedule", "Schedule", "warehouse", 1),
         new("goods", purchasing ? "Receive goods" : "Ship", "warehouse", 2),
         new("invoice", purchasing ? "Vendor invoice" : "Invoice", "accounting", 3),
         new("cash", purchasing ? "Record vendor payment" : "Record customer receipt", "accounting", 4),
         new("apply", purchasing ? "Apply payment" : "Apply receipt", "accounting", 5),
         new("prepayment", "Assign prepayment", "accounting", 0, true)],
        [new("order", "schedule"), new("schedule", "goods"), new("goods", "invoice"),
         new("invoice", "cash"), new("cash", "apply"), new("order", "prepayment")],
        Version: 2, Steps: OrderProcessSteps.Define(purchasing),
        Description: purchasing ? "Follow purchasing commitments through receiving, accrual, vendor billing and settlement." : "Follow commercial commitments through fulfillment, billing, cash receipt and settlement.",
        Objectives: ["Separate commercial commitments, physical movements and financial settlement.", "Understand departmental handoffs without changing permissions."],
        OrientationNote: "A process map, not a completion checklist or approval. Roles show typical ownership, not permissions. Billing and fulfillment can overlap; prepayment can happen early. Assigning prepayment is not invoice settlement, and closing an order does not settle its invoices.");

    public static ProcessPosition? Resolve(string? page, object? model = null)
    {
        var action = model switch
        {
            global::DERP.Web.Pages.OrderToCash.Orders.DetailsModel order => order.Finance.Action ?? order.SelectedOperation.Action,
            global::DERP.Web.Pages.ProcureToPay.Orders.DetailsModel order => order.Finance.Action ?? order.SelectedOperation.Action,
            global::DERP.Web.Pages.OrderToCash.Invoices.DetailsModel invoice => invoice.SelectedOperation.Action,
            global::DERP.Web.Pages.ProcureToPay.Invoices.DetailsModel invoice => invoice.SelectedOperation.Action,
            _ => null
        };
        if (model is global::DERP.Web.Pages.ProcureToPay.Invoices.DetailsModel bill && bill.Invoice is { Kind: global::DERP.Payables.InvoiceKind.ExpenseBill })
            return new(ExpenseBills, action == "Apply" ? "apply" : "invoice");
        return ResolveAction(page, action);
    }

    public static ProcessPosition? ResolveAction(string? page, string? action)
    {
        // Exact Razor page identities: setup pages under ProcureToPay are intentionally excluded.
        return page switch
        {
            "/OrderToCash/Orders/Index" or "/OrderToCash/Orders/New" or "/OrderToCash/Orders/Charges" => new(OrderToCash, "order"),
            "/ProcureToPay/Orders/Index" or "/ProcureToPay/Orders/New" => new(ProcureToPay, "order"),
            "/OrderToCash/Orders/Details" => new(OrderToCash, OrderStage(action)),
            "/ProcureToPay/Orders/Details" => new(ProcureToPay, OrderStage(action)),
            "/OrderToCash/Invoices/Index" => new(OrderToCash, "invoice"),
            "/ProcureToPay/Invoices/Index" => new(ProcureToPay, "invoice"),
            "/ProcureToPay/Invoices/New" => new(ExpenseBills, "bill"),
            "/OrderToCash/Invoices/Details" => new(OrderToCash, action == "Apply" ? "apply" : "invoice"),
            "/ProcureToPay/Invoices/Details" => new(ProcureToPay, action == "Apply" ? "apply" : "invoice"),
            "/OrderToCash/Receipts/Index" or "/OrderToCash/Receipts/New" or "/OrderToCash/Receipts/Details" => new(OrderToCash, "cash"),
            "/ProcureToPay/Payments/Index" or "/ProcureToPay/Payments/New" or "/ProcureToPay/Payments/Details" => new(ProcureToPay, "cash"),
            _ => null
        };
    }

    private static string OrderStage(string? action) => action switch
    {
        "Schedule" or "PreviewSchedule" => "schedule",
        "Ship" or "Receive" => "goods",
        "PrepareInvoice" or "PostInvoice" or "CancelInvoice" => "invoice",
        "RecordCash" or "PostCash" => "cash",
        "ApplyCash" => "apply",
        "AssignPayment" or "AssignCash" => "prepayment",
        _ => "order"
    };
}
