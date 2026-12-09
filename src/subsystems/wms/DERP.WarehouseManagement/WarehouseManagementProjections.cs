using DERP.Abstractions.Resources;

namespace DERP.ModuleDeclarations;

public static class WarehouseManagementProjections
{
    public static IReadOnlyList<ResourceProjectionDefinition> All { get; } = Array.AsReadOnly<ResourceProjectionDefinition>(
    [
        new ResourceProjectionDefinition("wms.work", "Warehouse work queue", ["wms.outbound", "wms.picking"], "Bounded released/active pick work; presentation and assignment are not authorization.") { Owner = "DERP.WarehouseManagement" },
    ]);
}
