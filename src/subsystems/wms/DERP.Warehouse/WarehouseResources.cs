using DERP.Abstractions.Resources;
using static DERP.Abstractions.Resources.DataClass;

namespace DERP.ModuleDeclarations;

/// <summary>Owner-contributed business resource definitions, independent of transport adapters.</summary>
public static class WarehouseResources
{
    public static IReadOnlyList<BusinessResourceDefinition> All { get; } = Array.AsReadOnly<BusinessResourceDefinition>(
    [
        R("warehouse.warehouses", "DERP.Warehouse", "Warehouses", Master, "Facilities, postal data and owned default-bin selection", "UUID; unique warehouse code", [], "Default-bin selection does not move stock; deactivate rather than delete."),
        R("warehouse.bins", "DERP.Warehouse", "Bins", Master, "Stock-holding positions within a warehouse", "UUID; warehouse-scoped code", ["warehouse.warehouses"], "Warehouse membership is immutable; default must be an active owned bin.", "warehouse.warehouses"),
        R("warehouse.allocations", "DERP.Warehouse", "Physical allocations", Transaction, "Grants, release/consumption events and command history", "Grant and command UUIDs", ["sales.orders", "inventory.items", "warehouse.bins"], "Allocation does not move stock; retained events protect all supported withdrawals."),
    ]);

    private const string Scoped = "Scope and inheritance apply; environment/command-line overrides and reload timing can differ from saved database values.";

    private static BusinessResourceDefinition R(string id, string owner, string name, DataClass kind,
        string description, string identity, string[] related, string caveats, string? parent = null) =>
        new(id, owner, name, description, kind, identity, Array.AsReadOnly(related), caveats, parent);
}
