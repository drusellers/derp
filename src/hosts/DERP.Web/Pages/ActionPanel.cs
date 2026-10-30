using DERP.Abstractions;

namespace DERP.Web.Pages;

// UI action identity only. Command authorization, graph evaluation and posting remain domain-owned.
public enum ActionKind
{
    RecordVendorPayment, PostVendorPayment, AssignVendorPayment,
    PostVendorInvoice, CancelVendorInvoice, ApplyVendorPayment,
    RecordCustomerReceipt, PostCustomerReceipt, AssignCustomerReceipt,
    PostCustomerInvoice, CancelCustomerInvoice, ApplyCustomerReceipt
}

public sealed record ActionDefinition(ActionKind Kind, string Command, ErpRole Owner, string Title,
    string Explanation, string SubmitLabel)
{
    public bool IsInvoice => Kind is ActionKind.PostVendorInvoice or ActionKind.CancelVendorInvoice or ActionKind.ApplyVendorPayment
        or ActionKind.PostCustomerInvoice or ActionKind.CancelCustomerInvoice or ActionKind.ApplyCustomerReceipt;
}

public static class ActionCatalog
{
    public static IReadOnlyList<ActionDefinition> All { get; } = Array.AsReadOnly(new[]
    {
        Define(ActionKind.RecordVendorPayment, "RecordCash", "payables", "Record a vendor payment",
            "Record money already paid to the vendor. This saves a draft; it does not send money or post accounting.", "Record draft"),
        Define(ActionKind.PostVendorPayment, "PostCash", "payables", "Review and post the vendor payment",
            "Review the amount and accounting date. Posting commits the payment and its General Ledger journal; funding assignment and invoice settlement are separate.", "Post vendor payment"),
        Define(ActionKind.AssignVendorPayment, "AssignCash", "payables", "Assign a posted vendor payment to this order",
            "Assign eligible posted money as order funding. This does not record a new payment or settle an invoice.", "Assign to this order"),
        Define(ActionKind.PostVendorInvoice, "PostInvoice", "payables", "Review and post the vendor invoice",
            "Review the invoice lines, amounts and accounting date. Posting records what you owe the vendor; it does not send money or move stock.", "Post invoice"),
        Define(ActionKind.CancelVendorInvoice, "CancelInvoice", "payables", "Cancel the draft vendor invoice",
            "Cancelling releases draft-reserved quantities; it does not reverse a posted bill or payment.", "Cancel draft invoice"),
        Define(ActionKind.ApplyVendorPayment, "ApplyCash", "payables", "Apply a vendor payment to the invoice",
            "Apply posted money to reduce the invoice’s outstanding balance. No new payment or General Ledger entry is created.", "Apply posted cash"),
        Define(ActionKind.RecordCustomerReceipt, "RecordCash", "receivables", "Record a customer receipt",
            "Record money already received from the customer. This saves a draft; it does not charge the customer or post accounting.", "Record draft"),
        Define(ActionKind.PostCustomerReceipt, "PostCash", "receivables", "Review and post the customer receipt",
            "Review the amount and accounting date. Posting commits the receipt and its General Ledger journal; funding assignment and invoice settlement are separate.", "Post customer receipt"),
        Define(ActionKind.AssignCustomerReceipt, "AssignCash", "receivables", "Assign a posted customer receipt to this order",
            "Assign eligible posted money as order funding. This does not record a new payment or settle an invoice.", "Assign to this order"),
        Define(ActionKind.PostCustomerInvoice, "PostInvoice", "receivables", "Review and post the customer invoice",
            "Review the invoice lines, amounts and accounting date. Posting records what the customer owes; it does not receive money or move stock.", "Post invoice"),
        Define(ActionKind.CancelCustomerInvoice, "CancelInvoice", "receivables", "Cancel the draft customer invoice",
            "Cancelling releases draft-reserved quantities; it does not reverse a posted invoice or receipt.", "Cancel draft invoice"),
        Define(ActionKind.ApplyCustomerReceipt, "ApplyCash", "receivables", "Apply a customer receipt to the invoice",
            "Apply posted money to reduce the invoice’s outstanding balance. No new receipt or General Ledger entry is created.", "Apply posted cash")
    });

    public static ActionDefinition Get(ActionKind kind) => All.Single(a => a.Kind == kind);
    // Existing wire commands stay compatible with routes, handlers, saved links and POST retries.
    public static ActionDefinition? FromFinance(string? command, bool purchasing) =>
        All.SingleOrDefault(a => a.Command == command && a.Owner.Id == (purchasing ? "payables" : "receivables"));

    private static ActionDefinition Define(ActionKind kind, string command, string owner, string title, string explanation, string submit) =>
        new(kind, command, ErpRoles.Get(owner), title, explanation, submit);
}

/// <summary>Typed shell input. The enum determines title, copy, owner color/icon and submit vocabulary.</summary>
public sealed record ActionPanelModel(string Id, ActionKind Kind, string? Context = null)
{
    public AccountingStage? AccountingStage { get; init; }
    public ActionDefinition Definition => ActionCatalog.Get(Kind);
    public string HeadingId => Id + "-title";
}
