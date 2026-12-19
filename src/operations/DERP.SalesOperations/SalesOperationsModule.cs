using DERP.Abstractions.Modules;

namespace DERP.ModuleDeclarations;

public sealed class SalesOperationsModule : IModule
{
    internal const string Key = "sales-operations";
    internal const string QualifiedKey = Key;

    public ModuleDefinition Definition { get; } = new(Key, "DERP.SalesOperations", "SalesOperations",
        "Coordinates sales lifecycle, shipping, billing and settlement with Stock and the General Ledger.", "operations")
    {
        Resources = SalesOperationsResources.All,
        Settings = SalesOperationsSettings.All,
        PublicSurfaceReviewed = true,
        BusinessCapabilities = [SalesOperationsPublicSurface.SubmitSalesOrder],
        Operations = SalesOperationsPublicSurface.Operations,
        Permissions = SalesOperationsPublicSurface.Permissions,
        CliRoots = ["sales", "ar"],
        Dependencies = ["DERP.Abstractions", "DERP.Data", "DERP.Configuration", "DERP.Customers", "DERP.Inventory", "DERP.Warehouse", "DERP.Sales", "DERP.Receivables", "DERP.Stock", "DERP.GL", "DERP.Tax"]
    };
}
