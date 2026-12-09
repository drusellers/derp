using DERP.Abstractions.Modules;

namespace DERP.ModuleDeclarations;

public sealed class InventoryModule : IModule
{
    public ModuleDefinition Definition { get; } = new("inventory", "DERP.Inventory", "Inventory",
        "Shared item identities, stocking units, standard selling prices and packaged measurements.", "subsystems", new("ims", "Inventory Management System"))
    {
        Resources = InventoryResources.All,
        PublicSurfaceReviewed = true,
        Operations = InventoryPublicSurface.Operations,
        Permissions = InventoryPublicSurface.Permissions,
        CliRoots = ["item"],
        Dependencies = ["DERP.Data"]
    };
}
