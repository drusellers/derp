using DERP.Abstractions.Modules;

namespace DERP.ModuleDeclarations;

public sealed class ReceivablesModule : IModule
{
    public ModuleDefinition Definition { get; } = new("receivables", "DERP.Receivables", "Receivables",
        "Customer invoices, receipts, applications and receivables settings.", "subsystems", new("fms", "Financial Management System"))
    {
        Projections = ReceivablesProjections.All,
        Resources = ReceivablesResources.All,
        Settings = ReceivablesSettings.All,
        PublicSurfaceReviewed = true,
        Operations = ReceivablesPublicSurface.Operations,
        Permissions = ReceivablesPublicSurface.Permissions,
        Dependencies = ["DERP.PaymentTerms", "DERP.Data"]
    };
}
