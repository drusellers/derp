using DERP.Abstractions.Modules;

namespace DERP.ModuleDeclarations;

public sealed class PaymentTermsModule : IModule
{
    public ModuleDefinition Definition { get; } = new("payment-terms", "DERP.PaymentTerms", "PaymentTerms",
        "Shared immutable payment-term definitions and pure payment-rule snapshots.", "subsystems", new("fms", "Financial Management System"))
    {
        Resources = PaymentTermsResources.All,
        Settings = PaymentTermsSettings.All,
        PublicSurfaceReviewed = true,
        Operations = PaymentTermsPublicSurface.Operations,
        Permissions = PaymentTermsPublicSurface.Permissions,
        CliRoots = ["terms"],
        Dependencies = ["DERP.Data"]
    };
}
