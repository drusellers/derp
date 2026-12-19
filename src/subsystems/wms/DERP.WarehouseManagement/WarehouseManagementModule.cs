using DERP.Abstractions.Modules;

namespace DERP.ModuleDeclarations;

public sealed class WarehouseManagementModule : IModule
{
    internal const string Key = "warehouse-execution";
    private const string Subsystem = "wms";
    internal const string QualifiedKey = Subsystem + "." + Key;

    public ModuleDefinition Definition { get; } = new(Key, "DERP.WarehouseManagement", "WarehouseManagement",
        "Warehouse execution: outbound shipments, pick tickets, protected staging, cartons and work queues.", "subsystems", new(Subsystem, "Warehouse Management System"))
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
