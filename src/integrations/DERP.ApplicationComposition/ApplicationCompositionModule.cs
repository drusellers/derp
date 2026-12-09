using DERP.Abstractions.Modules;

namespace DERP.ModuleDeclarations;

public sealed class ApplicationCompositionModule : IModule
{
    public ModuleDefinition Definition { get; } = new("application-composition", "DERP.ApplicationComposition",
        "Application composition", "Explicit shared module composition for Web, CLI and Worker hosts.", "integrations")
    {
        PublicSurfaceReviewed = true,
        Operations = ApplicationCompositionPublicSurface.Operations,
        Permissions = ApplicationCompositionPublicSurface.Permissions,
        Dependencies = ["DERP.FunctionalDesign", "DERP.Onboarding", "DERP.DataLoader", "DERP.EDI", "DERP.EdiIntegration", "DERP.PurchasingOperations", "DERP.SalesOperations", "DERP.Abstractions", "DERP.Configuration", "DERP.Data", "DERP.Email", "DERP.IAM", "DERP.Llm", "DERP.ModuleManagement", "DERP.EventManagement", "DERP.Tax", "DERP.UserInterfaceManagement", "DERP.Processes", "DERP.GL", "DERP.Payables", "DERP.PaymentTerms", "DERP.Receivables", "DERP.Inventory", "DERP.Planning", "DERP.Customers", "DERP.Vendors", "DERP.Sales", "DERP.Purchasing", "DERP.Stock", "DERP.Warehouse", "DERP.WarehouseManagement"]
    };
}
