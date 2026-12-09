using DERP.Abstractions.Resources;

namespace DERP.ModuleDeclarations;

public static class SalesProjections
{
    public static IReadOnlyList<ResourceProjectionDefinition> All { get; } = Array.AsReadOnly<ResourceProjectionDefinition>(
    [
        new ResourceProjectionDefinition("sales.order-preview", "Sales order actions", ["sales.orders", "receivables.order-finance", "warehouse.allocations", "sales.shipments"], "Current allowed/blocked operations are not a grant to execute.") { Owner = "DERP.Sales" },
        new ResourceProjectionDefinition("sales.shipment-preview", "Shipment preview", ["sales.shipments", "sales.orders", "warehouse.allocations", "stock.movements"], "No stock posting or reservation.") { Owner = "DERP.Sales" },
    ]);
}
