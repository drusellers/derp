using DERP.Abstractions.Modules;

namespace DERP.ModuleDeclarations;

public sealed class SalesModule : IModule
{
    public ModuleDefinition Definition { get; } = new("sales", "DERP.Sales", "Sales",
        "Sales orders, lifecycle decisions, shipment records and retained tax evidence.", "subsystems", new("oms", "Order Management System"))
    {
        Projections = SalesProjections.All,
        Resources = SalesResources.All,
        PublicSurfaceReviewed = true,
        Operations = SalesPublicSurface.Operations,
        Permissions = SalesPublicSurface.Permissions,
        Dependencies = ["DERP.Data"]
    };
}
