using DERP.Abstractions.Resources;
using static DERP.Abstractions.Resources.DataClass;

namespace DERP.ModuleDeclarations;

/// <summary>Owner-contributed business resource definitions, independent of transport adapters.</summary>
public static class ReceivablesResources
{
    public static IReadOnlyList<BusinessResourceDefinition> All { get; } = Array.AsReadOnly<BusinessResourceDefinition>(
    [
        R("receivables.financial-settings", "DERP.Receivables", "Customer financial settings", DataClass.Configuration, "Customer payment-term defaults and credit limits", "Customer UUID; version", ["customers.customers", "payment-terms.definitions"], "Defaults govern future decisions; balances are derived, not editable settings."),
        R("receivables.invoices", "DERP.Receivables", "Customer invoices", Transaction, "Invoices, lines and allocated tax snapshots", "UUID; invoice number", ["sales.orders", "customers.customers", "gl.journals"], "Prepare/post/cancel through OrderToCash; posting is not CRUD."),
        R("receivables.receipts", "DERP.Receivables", "Customer cash receipts", Transaction, "Cash receipts and immutable settlement applications", "UUID; receipt number", ["customers.customers", "receivables.invoices", "gl.journals"], "Cash receipt is not a goods receipt; applications do not post another journal."),
        R("receivables.order-finance", "DERP.Receivables", "Sales order terms and funding", Transaction, "Captured terms and receipt funding assignments", "Order/funding UUID", ["sales.orders", "receivables.receipts", "payment-terms.definitions"], "Snapshots are transaction data, not current partner policy."),
    ]);

    private const string Scoped = "Scope and inheritance apply; environment/command-line overrides and reload timing can differ from saved database values.";

    private static BusinessResourceDefinition R(string id, string owner, string name, DataClass kind,
        string description, string identity, string[] related, string caveats, string? parent = null) =>
        new(id, owner, name, description, kind, identity, Array.AsReadOnly(related), caveats, parent);
}
