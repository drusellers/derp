using DERP.Abstractions.Modules;

namespace DERP.ModuleDeclarations;

public sealed class FunctionalDesignModule : IModule
{
    public ModuleDefinition Definition { get; } = new("functional-design", "DERP.FunctionalDesign", "FunctionalDesign",
        "Versioned setup interviews, reviewed configuration plans and atomic application evidence.", "business-configuration")
    {
        Projections = FunctionalDesignProjections.All,
        Resources = FunctionalDesignResources.All,
        PublicSurfaceReviewed = true,
        Operations = FunctionalDesignPublicSurface.Operations,
        Permissions = FunctionalDesignPublicSurface.Permissions,
        CliRoots = ["fdd"],
        Dependencies = ["DERP.EventManagement", "DERP.Configuration", "DERP.Email", "DERP.Llm", "DERP.Tax", "DERP.GL", "DERP.SalesOperations", "DERP.PurchasingOperations", "DERP.Customers", "DERP.Warehouse"]
    };
}
