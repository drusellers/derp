using DERP.Abstractions.Resources;

namespace DERP.ModuleDeclarations;

public static class PurchasingProjections
{
    public static IReadOnlyList<ResourceProjectionDefinition> All { get; } = Array.AsReadOnly<ResourceProjectionDefinition>(
    [
        new ResourceProjectionDefinition("purchasing.order-preview", "Purchase order actions", ["purchasing.orders", "payables.order-finance", "purchasing.receipts"], "Current preview; commands recheck authorization and state.") { Owner = "DERP.Purchasing" },
        new ResourceProjectionDefinition("purchasing.receipt-preview", "Receiving preview", ["purchasing.receipts", "purchasing.orders", "stock.movements", "warehouse.bins", "gl.accounts"], "No receipt, stock or journal posting.") { Owner = "DERP.Purchasing" },
        new ResourceProjectionDefinition("purchasing.schedule-preview", "Purchase schedule preview", ["purchasing.schedules", "purchasing.orders", "warehouse.warehouses"], "Advisory logistics decision.") { Owner = "DERP.Purchasing" },
    ]);
}
