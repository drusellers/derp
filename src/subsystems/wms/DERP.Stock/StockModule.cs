using DERP.Abstractions.Modules;

namespace DERP.ModuleDeclarations;

public sealed class StockModule : IModule
{
    public ModuleDefinition Definition { get; } = new("stock", "DERP.Stock", "Stock",
        "Quantity-only inventory movements, receipts, issues, adjustments and transfers.", "subsystems", new("wms", "Warehouse Management System"))
    {
        Events = DERP.Stock.StockEvents.Definitions,
        Projections = StockProjections.All,
        Resources = StockResources.All,
        PublicSurfaceReviewed = true,
        Operations = StockPublicSurface.Operations,
        Permissions = StockPublicSurface.Permissions,
        CliRoots = ["stock"],
        Dependencies = ["DERP.Inventory", "DERP.Warehouse"]
    };
}
