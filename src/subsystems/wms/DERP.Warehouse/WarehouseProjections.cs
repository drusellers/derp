using DERP.Abstractions.Resources;

namespace DERP.ModuleDeclarations;

public static class WarehouseProjections
{
    public static IReadOnlyList<ResourceProjectionDefinition> All { get; } = Array.AsReadOnly<ResourceProjectionDefinition>(
    [
        new ResourceProjectionDefinition("warehouse.allocation-preview", "Allocation preview", ["warehouse.allocations", "sales.orders", "stock.movements", "warehouse.bins"], "Read effect, even when transported with POST; command checks remain authoritative.") { Owner = "DERP.Warehouse" },
    ]);
}
