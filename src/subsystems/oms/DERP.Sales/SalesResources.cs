using DERP.Abstractions.Resources;
using static DERP.Abstractions.Resources.DataClass;

namespace DERP.ModuleDeclarations;

/// <summary>Owner-contributed business resource definitions, independent of transport adapters.</summary>
public static class SalesResources
{
    public static IReadOnlyList<BusinessResourceDefinition> All { get; } = Array.AsReadOnly<BusinessResourceDefinition>(
    [
        R("sales.orders", "DERP.Sales", "Sales orders", Transaction, "Commercial orders, lines and lifecycle evidence, including reviewed EDI draft creation", "UUID; order number; caller command UUID", ["customers.customers", "inventory.items"], "Draft is still transactional; submission freezes commercial content; approval is explicit."),
        R("sales.schedules", "DERP.Sales", "Sales line schedules", Transaction, "Mutable logistics plans separate from commercial terms", "Sales order line UUID", ["sales.orders", "warehouse.warehouses"], "Does not reserve stock.", "sales.orders"),
        R("sales.shipments", "DERP.Sales", "Sales shipments", Transaction, "Immutable quantity shipment documents and lines", "Shipment/command UUID", ["sales.orders", "stock.movements", "warehouse.allocations"], "Posting is atomic through SalesAccounting; quantity-only, not invoice or COGS.", "sales.orders"),
        R("sales.tax-calculations", "DERP.Sales", "Sales tax calculations", Transaction, "Retained calculation batches and tax components", "Calculation/command UUID", ["sales.orders", "sales.tax-settings"], "Snapshots are evidence, not current tax configuration.", "sales.orders"),
        R("sales.freight-calculations", "DERP.Sales", "Freight calculations", Transaction, "Immutable quote, routing and rate evidence", "Calculation/command UUID", ["sales.orders", "sales.freight-settings", "sales.ship-via"], "A quote is retained transaction evidence, not a sent carrier request.", "sales.orders"),
    ]);

    private const string Scoped = "Scope and inheritance apply; environment/command-line overrides and reload timing can differ from saved database values.";

    private static BusinessResourceDefinition R(string id, string owner, string name, DataClass kind,
        string description, string identity, string[] related, string caveats, string? parent = null) =>
        new(id, owner, name, description, kind, identity, Array.AsReadOnly(related), caveats, parent);
}
