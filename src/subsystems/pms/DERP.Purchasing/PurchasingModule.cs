using DERP.Abstractions.Modules;

namespace DERP.ModuleDeclarations;

public sealed class PurchasingModule : IModule
{
    internal const string QualifiedKey = "pms.purchasing";

    public ModuleDefinition Definition { get; } = new("purchasing", "DERP.Purchasing", "Purchasing",
        "Purchase orders, lifecycle decisions and immutable physical receipt records.", "subsystems", new("pms", "Purchasing Management System"))
    {
        Projections = PurchasingProjections.All,
        Resources = PurchasingResources.All,
        PublicSurfaceReviewed = true,
        Operations = PurchasingPublicSurface.Operations,
        BusinessCapabilities = [PurchasingPublicSurface.ViewIncomingPurchaseOrders],
        Permissions = PurchasingPublicSurface.Permissions,
        Dependencies = ["DERP.Data"]
    };
}
