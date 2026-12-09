using DERP.Abstractions.Modules;

namespace DERP.ModuleDeclarations;

public sealed class PayablesModule : IModule
{
    public ModuleDefinition Definition { get; } = new("payables", "DERP.Payables", "Payables",
        "Vendor invoices, expense bills, payments, applications and payables settings.", "subsystems", new("fms", "Financial Management System"))
    {
        Projections = PayablesProjections.All,
        Resources = PayablesResources.All,
        Settings = PayablesSettings.All,
        PublicSurfaceReviewed = true,
        Operations = PayablesPublicSurface.Operations,
        Permissions = PayablesPublicSurface.Permissions,
        Dependencies = ["DERP.PaymentTerms", "DERP.Data"]
    };
}
