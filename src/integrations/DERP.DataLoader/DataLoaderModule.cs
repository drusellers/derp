using DERP.Abstractions.Modules;

namespace DERP.ModuleDeclarations;

public sealed class DataLoaderModule : IModule
{
    public ModuleDefinition Definition { get; } = new("data-loader", "DERP.DataLoader", "DataLoader",
        "Strict JSON data-directory validation, preview and atomic setup loading.", "integrations")
    {
        PublicSurfaceReviewed = true,
        Operations = DataLoaderPublicSurface.Operations,
        Permissions = DataLoaderPublicSurface.Permissions,
        CliRoots = ["data-load"],
        Dependencies = ["DERP.Receivables", "DERP.Customers", "DERP.Vendors", "DERP.Inventory", "DERP.Warehouse", "DERP.GL", "DERP.Configuration", "DERP.PurchasingOperations"]
    };
}
