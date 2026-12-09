using DERP.Abstractions.Resources;
using static DERP.Abstractions.Resources.DataClass;

namespace DERP.ModuleDeclarations;

/// <summary>Owner-contributed business resource definitions, independent of transport adapters.</summary>
public static class PayablesResources
{
    public static IReadOnlyList<BusinessResourceDefinition> All { get; } = Array.AsReadOnly<BusinessResourceDefinition>(
    [
        R("payables.financial-settings", "DERP.Payables", "Vendor financial settings", DataClass.Configuration, "Vendor term defaults and supplier-provided credit limits", "Vendor UUID; version", ["vendors.vendors", "payment-terms.definitions"], "Do not put financial policy or balances into the vendor master."),
        R("payables.invoices", "DERP.Payables", "Vendor invoices and expense bills", Transaction, "Receipt-matched invoices, standalone expense bills, lines and operation evidence", "UUID; internal and vendor invoice numbers", ["vendors.vendors", "purchasing.receipts", "gl.journals"], "Drafts reserve selections; posted invoices cannot be cancelled or edited."),
        R("payables.evidence", "DERP.Payables", "Payables operation evidence", Transaction, "Retained invoice/payment workflow decisions", "Command UUID; sequence", ["payables.invoices", "payables.payments"], "Shared immutable operation evidence, not editable invoice or payment state."),
        R("payables.payments", "DERP.Payables", "Vendor payments", Transaction, "Cash payments and settlement applications", "UUID; payment number", ["vendors.vendors", "payables.invoices", "gl.journals"], "No bank transmission; settlement is not a second journal."),
        R("payables.order-finance", "DERP.Payables", "Purchase order terms and funding", Transaction, "Captured purchase terms and payment assignments", "Order/funding UUID", ["purchasing.orders", "payables.payments", "payment-terms.definitions"], "Captured policy is transaction evidence."),
    ]);

    private const string Scoped = "Scope and inheritance apply; environment/command-line overrides and reload timing can differ from saved database values.";

    private static BusinessResourceDefinition R(string id, string owner, string name, DataClass kind,
        string description, string identity, string[] related, string caveats, string? parent = null) =>
        new(id, owner, name, description, kind, identity, Array.AsReadOnly(related), caveats, parent);
}
