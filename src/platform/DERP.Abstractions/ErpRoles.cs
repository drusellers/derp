namespace DERP.Abstractions;

/// <summary>Workspace responsibility metadata, not IAM roles or command permissions.</summary>
public sealed record ErpRole(string Id, string Name, string Icon, string Color, string Responsibility);

public static class ErpRoles
{
    public const string AdministratorId = "administrator";

    // Business owner interviews have their own versioned contract. Presentation-only platform
    // roles do not add required business contacts or operational queues.
    public static IReadOnlyList<ErpRole> BusinessOwners { get; } = Array.AsReadOnly(new ErpRole[]
    {
        new("sales", "Sales", "fa-handshake", "#2563eb", "Own customer commitments, agreed prices and sales orders; hand accepted orders to fulfillment and billing."),
        new("purchasing", "Purchasing", "fa-cart-shopping", "#7c3aed", "Own supplier commitments, agreed costs and purchase orders; coordinate delivery with suppliers."),
        new("planning", "Planning", "fa-calendar-days", "#0e7490", "Review shortages, maintain schedules and prepare purchase proposals for buyer review."),
        new("warehouse", "Warehouse", "fa-warehouse", "#b45309", "Receive, ship and move physical stock; verify quantities and warehouses."),
        new("receivables", "Accounts receivable", "fa-file-invoice-dollar", "#047857", "Bill customers, record incoming payments and apply receipts to invoices."),
        new("payables", "Accounts payable", "fa-money-check-dollar", "#be185d", "Match supplier invoices to receipts, record outgoing payments and settle invoices."),
        new("accounting", "Accounting", "fa-book-open", "#475569", "Maintain the chart and posting accounts, review journals and reconcile the ledger."),
        new("setup", "Implementation lead", "fa-sliders", "#4338ca", "Coordinate setup, identify business owners and review functional design decisions.")
    });

    public static IReadOnlyList<ErpRole> All { get; } = Array.AsReadOnly<ErpRole>(
    [
        .. BusinessOwners,
        new(AdministratorId, "Administrator", "fa-shield-halved", "#334155", "Monitor database health, event delivery and scheduled jobs.")
    ]);

    public static ErpRole Get(string id) => All.Single(r => r.Id == id);
}
