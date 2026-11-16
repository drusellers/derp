namespace DERP.Web.Pages;

// Orientation metadata only: neither document progress nor permission to execute an action.
public sealed record ProcessLane(string Id, string Label);
public sealed record ProcessStage(string Id, string Label, string Lane, int Column, bool IsBranch = false);
public sealed record ProcessEdge(string From, string To);
public sealed record ProcessDefinition(string Id, string Label, IReadOnlyList<ProcessLane> Lanes,
    IReadOnlyList<ProcessStage> Stages, IReadOnlyList<ProcessEdge> Edges);
public sealed record ProcessPosition(ProcessDefinition Definition, string CurrentStage)
{
    public string CurrentLabel => Definition.Stages.Single(s => s.Id == CurrentStage).Label;
}

public static class ProcessMap
{
    public static ProcessDefinition OrderToCash { get; } = Define(false);
    public static ProcessDefinition ProcureToPay { get; } = Define(true);
    public static ProcessDefinition ExpenseBills { get; } = new("expense-bills", "Vendor expense bills",
        [new("accounting", "Accounts payable")],
        [new("bill", "Enter bill", "accounting", 0), new("invoice", "Review and post", "accounting", 1),
         new("cash", "Record and post payment", "accounting", 2), new("apply", "Apply payment", "accounting", 3)],
        [new("bill", "invoice"), new("invoice", "cash"), new("cash", "apply")]);

    private static ProcessDefinition Define(bool purchasing) => new(
        purchasing ? "procure-to-pay" : "order-to-cash", purchasing ? "Procure to Pay" : "Order to Cash",
        [new("commercial", purchasing ? "Purchasing" : "Sales"), new("warehouse", "Warehouse"), new("accounting", "Accounting")],
        [new("order", purchasing ? "Purchase order" : "Order", "commercial", 0),
         new("schedule", "Schedule", "warehouse", 1),
         new("goods", purchasing ? "Receive goods" : "Ship", "warehouse", 2),
         new("invoice", purchasing ? "Vendor invoice" : "Invoice", "accounting", 3),
         new("cash", purchasing ? "Record vendor payment" : "Record customer receipt", "accounting", 4),
         new("apply", purchasing ? "Apply payment" : "Apply receipt", "accounting", 5),
         new("prepayment", "Assign prepayment", "accounting", 0, true)],
        [new("order", "schedule"), new("schedule", "goods"), new("goods", "invoice"),
         new("invoice", "cash"), new("cash", "apply"), new("order", "prepayment")]);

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
