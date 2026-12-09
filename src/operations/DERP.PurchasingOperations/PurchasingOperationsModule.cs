using DERP.Abstractions.Modules;

namespace DERP.ModuleDeclarations;

public sealed class PurchasingOperationsModule : IModule
{
    public ModuleDefinition Definition { get; } = new("purchasing-operations", "DERP.PurchasingOperations", "PurchasingOperations",
        "Coordinates purchasing, receiving, vendor billing and settlement with Stock and the General Ledger.", "operations")
    {
        Resources = PurchasingOperationsResources.All,
        Settings = PurchasingOperationsSettings.All,
        PublicSurfaceReviewed = true,
        Operations = PurchasingOperationsPublicSurface.Operations,
        Permissions = PurchasingOperationsPublicSurface.Permissions,
        CliRoots = ["purchasing", "ap", "planning supplier-item"],
        Dependencies = ["DERP.Abstractions", "DERP.Data", "DERP.Configuration", "DERP.Vendors", "DERP.Inventory", "DERP.Warehouse", "DERP.Purchasing", "DERP.Payables", "DERP.Stock", "DERP.GL"]
    };
}
