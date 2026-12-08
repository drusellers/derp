using System.ComponentModel.DataAnnotations;
using DERP.Abstractions;
using DERP.PaymentTerms;

namespace DERP.Web.Pages;

public sealed class OrderFinanceInput
{
    public Guid CommandId { get; set; } = Guid.NewGuid();
    public Guid DocumentId { get; set; } = Guid.NewGuid();
    public string? Action { get; set; }
    public Guid? CashId { get; set; }
    public Guid? InvoiceId { get; set; }
    public DateOnly? Date { get; set; }
    public decimal Amount { get; set; }
    [StringLength(200)] public string? Reference { get; set; }
    [StringLength(50)] public string? Method { get; set; }
    [StringLength(1000)] public string? Reason { get; set; }
}

/// <summary>Presentation only. Current facts guide the next form; command boundaries approve execution.</summary>
public sealed record OrderWorkspace(Guid OrderId, string OrderNumber, string Partner, bool Purchasing,
    bool Active, CreditCheck Credit, OrderFinanceSnapshot Snapshot, string Operation, OrderFinanceInput Input)
{
    public FinanceActionDefinition? SelectedAction => FinanceActionRegistry.FromFinance(Input.Action, Purchasing);
    public ActionPanelModel? Panel => SelectedAction is { } action
        ? new("order-finance", action.Kind, $"{Partner} · {(Purchasing ? "Purchase order" : "Sales order")} {OrderNumber}") { AccountingStage = AccountingStage } : null;
    public string OrderPage => Purchasing ? "/ProcureToPay/Orders/Details" : "/OrderToCash/Orders/Details";
    public string CashPage => Purchasing ? "/ProcureToPay/Payments/Details" : "/OrderToCash/Receipts/Details";
    public string InvoicePage => Purchasing ? "/ProcureToPay/Invoices/Details" : "/OrderToCash/Invoices/Details";
    public bool NeedsFunding => Active && Credit.Prepay && !Credit.ReleaseAllowed;
    public decimal Shortfall => Math.Max(0, Credit.OrderTotal - Credit.Funded);
    public OrderCashRow? Cash => Snapshot.Cash.SingleOrDefault(c => c.Id == Input.CashId);
    public OrderInvoiceRow? Invoice => Snapshot.Invoices.SingleOrDefault(i => i.Id == Input.InvoiceId);
    public static IReadOnlyList<string> Actions { get; } = Array.AsReadOnly(FinanceActionRegistry.All.Select(a => a.Command).Distinct().ToArray());
    public string CashName => Purchasing ? "vendor payment" : "customer receipt";
    public AccountingStage? AccountingStage => Input.Action switch
    {
        "RecordCash" => new(AccountingPhase.Prepare, CashName),
        "PostCash" when Cash is { Status: "Draft" } => new(AccountingPhase.ReviewPost, CashName),
        "PostInvoice" when Invoice is { Status: "Draft" } => new(AccountingPhase.ReviewPost, Purchasing ? "vendor invoice" : "customer invoice"),
        _ => null
    };

    public string? SuggestedAction => NeedsFunding
        ? Snapshot.Cash.Any(c => c.Status == "Draft" && c.SourceOrderId == OrderId) ? "PostCash"
            : Snapshot.Cash.Any(c => c.CanAssign) ? "AssignCash" : "RecordCash"
        : Snapshot.Invoices.Any(i => i.Status == "Draft") ? "PostInvoice"
            : Snapshot.Invoices.Any(i => i.Status == "Posted" && i.Remaining > 0) ? "ApplyCash" : null;

    public void Initialize(string? action, Guid? cashId, Guid? invoiceId, DateOnly today)
    {
        Input.Action = action ?? SuggestedAction;
        Input.CashId = cashId;
        Input.InvoiceId = invoiceId;
        Input.Date = today;
        Input.Reference = $"{(Purchasing ? "PO" : "SO")} {OrderNumber}";
        if (Input.Action == "PostCash" && cashId is null)
        {
            var drafts = Snapshot.Cash.Where(c => c.Status == "Draft" && c.SourceOrderId == OrderId).ToArray();
            if (drafts.Length == 1) Input.CashId = drafts[0].Id;
        }
        if (invoiceId is null && Input.Action is "PostInvoice" or "ApplyCash")
            Input.InvoiceId = Snapshot.Invoices.FirstOrDefault(i => Input.Action == "PostInvoice"
                ? i.Status == "Draft" : i.Status == "Posted" && i.Remaining > 0)?.Id;
        Input.Amount = NeedsFunding ? Shortfall : Invoice?.Remaining ?? 0;
    }
}
