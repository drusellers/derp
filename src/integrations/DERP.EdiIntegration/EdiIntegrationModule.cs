using DERP.Abstractions.Modules;

namespace DERP.ModuleDeclarations;

public sealed class EdiIntegrationModule : IModule
{
    public ModuleDefinition Definition { get; } = new("edi-integration", "DERP.EdiIntegration", "EdiIntegration",
        "Durable EDI management, exact partner item/location references, reviewed inbound 850 drafts, retained exception resolution and test-only outbound previews.", "integrations")
    {
        Projections = EdiIntegrationProjections.All,
        Resources = EdiIntegrationResources.All,
        Settings = EdiIntegrationSettings.All,
        PublicSurfaceReviewed = true,
        Events = global::DERP.EdiIntegration.EdiEvents.Definitions,
        Operations = EdiIntegrationPublicSurface.Operations,
        Permissions = EdiIntegrationPublicSurface.Permissions,
        CliRoots = ["edi receive", "edi inbox", "edi document", "edi transaction", "edi item-reference", "edi location-reference", "edi metrics", "edi attention"],
        Dependencies = ["DERP.EDI", "DERP.Customers", "DERP.SalesOperations", "DERP.Abstractions", "DERP.Data", "DERP.Vendors", "DERP.Inventory", "DERP.Purchasing"]
    };
}
