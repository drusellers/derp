using DERP.Abstractions.Resources;

namespace DERP.ModuleDeclarations;

public static class StockProjections
{
    public static IReadOnlyList<ResourceProjectionDefinition> All { get; } = Array.AsReadOnly<ResourceProjectionDefinition>(
    [
        new ResourceProjectionDefinition("stock.on-hand", "Stock on hand", ["stock.movements", "warehouse.allocations"], "Derived posted quantity and protected availability; not editable balances.") { Owner = "DERP.Stock" },
    ]);
}
