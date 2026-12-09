using DERP.Abstractions.Modules;

namespace DERP.ModuleDeclarations;

public sealed class PurchasingModule : IModule
{
    public ModuleDefinition Definition { get; } = new("purchasing", "DERP.Purchasing", "Purchasing",
        "Purchase orders, lifecycle decisions and immutable physical receipt records.", "subsystems", new("pms", "Purchasing Management System"))
    {
        Projections = PurchasingProjections.All,
        Resources = PurchasingResources.All,
        PublicSurfaceReviewed = true,
        Operations = PurchasingPublicSurface.Operations,
        Permissions = PurchasingPublicSurface.Permissions,
        Dependencies = ["DERP.Data"]
    };
}
