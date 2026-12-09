using DERP.Abstractions.Modules;

namespace DERP.ModuleDeclarations;

public sealed class WarehouseModule : IModule
{
    public ModuleDefinition Definition { get; } = new("warehouse", "DERP.Warehouse", "Warehouse",
        "Warehouse facilities, bins, postal origins and physical allocation records; posted quantities belong to Stock.", "subsystems", new("wms", "Warehouse Management System"))
    {
        Projections = WarehouseProjections.All,
        Resources = WarehouseResources.All,
        PublicSurfaceReviewed = true,
        Operations = WarehousePublicSurface.Operations,
        Permissions = WarehousePublicSurface.Permissions,
        CliRoots = ["warehouse"],
        Dependencies = ["DERP.Data"]
    };
}
