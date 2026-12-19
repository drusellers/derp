using DERP.Abstractions.Modules;

namespace DERP.ModuleDeclarations;

public sealed class WarehouseManagementModule : IModule
{
    public ModuleDefinition Definition { get; } = new("warehouse-execution", "DERP.WarehouseManagement", "WarehouseManagement",
        "Warehouse execution: outbound shipments, pick tickets, protected staging, cartons and work queues.", "subsystems", new("wms", "Warehouse Management System"))
    {
        Projections = WarehouseManagementProjections.All,
        Resources = WarehouseManagementResources.All,
        Settings = WarehouseManagementSettings.All,
        PublicSurfaceReviewed = true,
        BusinessCapabilities = [WarehouseManagementPublicSurface.ConfirmPick],
        Operations = WarehouseManagementPublicSurface.Operations,
        Permissions = WarehouseManagementPublicSurface.Permissions,
        CliRoots = ["warehouse-work"],
        Dependencies = ["DERP.SalesOperations"]
    };
}
