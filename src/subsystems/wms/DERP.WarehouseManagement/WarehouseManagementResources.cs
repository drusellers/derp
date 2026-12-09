using DERP.Abstractions.Resources;
using static DERP.Abstractions.Resources.DataClass;

namespace DERP.ModuleDeclarations;

/// <summary>Owner-contributed business resource definitions, independent of transport adapters.</summary>
public static class WarehouseManagementResources
{
    public static IReadOnlyList<BusinessResourceDefinition> All { get; } = Array.AsReadOnly<BusinessResourceDefinition>(
    [
        R("wms.execution-policy", "DERP.WarehouseManagement", "Warehouse execution policy", DataClass.Configuration, "Independent picking and packing requirements per warehouse", "Warehouse UUID and expected version", ["warehouse.warehouses"], "Domain-owned fields; no environment override; fresh reviewed FDD checks existing policy."),
        R("wms.outbound", "DERP.WarehouseManagement", "Outbound shipments", Transaction, "Physical execution intent and shipment lines", "UUID; OUT document number; caller command UUID", ["sales.orders", "warehouse.warehouses", "warehouse.allocations"], "Draft through dispatch; dispatch atomically creates immutable Sales fulfillment and Stock issues."),
        R("wms.picking", "DERP.WarehouseManagement", "Picking work", Transaction, "Durable tickets, assignments and immutable confirmations", "Ticket UUID/PICK number; confirmation command UUID", ["wms.outbound", "warehouse.allocations", "stock.movements"], "Pick and unpick relocate stock and its reservation atomically; shortages return work reservations to demand."),
        R("wms.cartons", "DERP.WarehouseManagement", "Cartons", Transaction, "Physical cartons and exact shipment-line contents", "UUID; label unique within shipment", ["wms.outbound"], "Packing creates no stock balance; closed cartons must be reopened before edits; dispatched contents are immutable."),
        R("wms.history", "DERP.WarehouseManagement", "Warehouse execution evidence", Transaction, "Immutable command receipts and result snapshots", "Command UUID", ["wms.outbound", "wms.execution-policy"], "Changed request or actor cannot reuse a command UUID; no history CRUD."),
    ]);

    private const string Scoped = "Scope and inheritance apply; environment/command-line overrides and reload timing can differ from saved database values.";

    private static BusinessResourceDefinition R(string id, string owner, string name, DataClass kind,
        string description, string identity, string[] related, string caveats, string? parent = null) =>
        new(id, owner, name, description, kind, identity, Array.AsReadOnly(related), caveats, parent);
}
