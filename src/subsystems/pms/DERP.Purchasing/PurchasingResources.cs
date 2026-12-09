using DERP.Abstractions.Resources;
using static DERP.Abstractions.Resources.DataClass;

namespace DERP.ModuleDeclarations;

/// <summary>Owner-contributed business resource definitions, independent of transport adapters.</summary>
public static class PurchasingResources
{
    public static IReadOnlyList<BusinessResourceDefinition> All { get; } = Array.AsReadOnly<BusinessResourceDefinition>(
    [
        R("purchasing.supplier-items", "DERP.Purchasing", "Supplier items", Master, "Commercial vendor-item relationships, prices, preference and lead times", "Vendor UUID + item UUID", ["vendors.vendors", "inventory.items"], "Audited natural-key maintenance; inactive vendor eligibility and preferred supplier rules apply."),
        R("purchasing.orders", "DERP.Purchasing", "Purchase orders", Transaction, "Orders, agreed-cost lines and retained lifecycle evidence", "UUID; order number; command UUID", ["vendors.vendors", "inventory.items"], "Explicit submit/review; receiving, billing and settlement remain separate."),
        R("purchasing.schedules", "DERP.Purchasing", "Purchase line schedules", Transaction, "Expected receiving dates and destinations", "Purchase order line UUID", ["purchasing.orders", "warehouse.warehouses"], "Logistics maintenance does not receive goods.", "purchasing.orders"),
        R("purchasing.receipts", "DERP.Purchasing", "Purchase goods receipts", Transaction, "Immutable receipts, financial lines and child bin movements", "Receipt/command UUID", ["purchasing.orders", "stock.movements", "gl.journals"], "Atomic Stock/accrual integration through PurchasingAccounting.", "purchasing.orders"),
    ]);

    private const string Scoped = "Scope and inheritance apply; environment/command-line overrides and reload timing can differ from saved database values.";

    private static BusinessResourceDefinition R(string id, string owner, string name, DataClass kind,
        string description, string identity, string[] related, string caveats, string? parent = null) =>
        new(id, owner, name, description, kind, identity, Array.AsReadOnly(related), caveats, parent);
}
