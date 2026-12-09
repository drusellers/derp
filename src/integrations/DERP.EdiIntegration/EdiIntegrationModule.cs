using DERP.Abstractions.Modules;

namespace DERP.ModuleDeclarations;

public sealed class EdiIntegrationModule : IModule
{
    public ModuleDefinition Definition { get; } = new("edi-integration", "DERP.EdiIntegration", "EdiIntegration",
        "Vendor-linked EDI trading-partner enrollment and test-only outbound purchase-order 850 previews.", "integrations")
    {
        Projections = EdiIntegrationProjections.All,
        Resources = EdiIntegrationResources.All,
        Settings = EdiIntegrationSettings.All,
        PublicSurfaceReviewed = true,
        Operations = EdiIntegrationPublicSurface.Operations,
        Permissions = EdiIntegrationPublicSurface.Permissions,
        Dependencies = ["DERP.EDI", "DERP.Customers", "DERP.SalesOperations", "DERP.Abstractions", "DERP.Data", "DERP.Vendors", "DERP.Inventory", "DERP.Purchasing"]
    };
}
