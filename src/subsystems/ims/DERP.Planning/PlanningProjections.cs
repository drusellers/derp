using DERP.Abstractions.Resources;

namespace DERP.ModuleDeclarations;

public static class PlanningProjections
{
    public static IReadOnlyList<ResourceProjectionDefinition> All { get; } = Array.AsReadOnly<ResourceProjectionDefinition>(
    [
        new ResourceProjectionDefinition("planning.shortages", "Shortages", ["inventory.items", "warehouse.warehouses", "stock.movements", "sales.orders", "sales.schedules", "purchasing.orders", "purchasing.schedules", "purchasing.supplier-items"], "Current advisory snapshot; inspect completeness and issues.") { Owner = "DERP.Planning" },
        new ResourceProjectionDefinition("planning.inventory", "Inventory planning", ["inventory.items", "warehouse.warehouses", "stock.movements", "sales.orders", "sales.schedules", "purchasing.orders", "purchasing.schedules", "planning.proposals"], "Read-only inquiry, not persisted balances or automatic buying.") { Owner = "DERP.Planning" },
        new ResourceProjectionDefinition("planning.atp", "Available to promise", ["inventory.items", "warehouse.warehouses", "stock.movements", "sales.orders", "sales.schedules", "purchasing.orders", "purchasing.schedules"], "Draft item-picker inquiry; no new HTTP endpoint.") { Owner = "DERP.Planning" },
        new ResourceProjectionDefinition("planning.proposal-preview", "Purchase proposal preview", ["planning.proposals", "inventory.items", "warehouse.warehouses", "stock.movements", "sales.orders", "purchasing.orders", "purchasing.supplier-items"], "Advisory; refresh/conversion replans current data.") { Owner = "DERP.Planning" },
    ]);
}
