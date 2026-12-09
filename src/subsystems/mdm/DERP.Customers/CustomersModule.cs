using DERP.Abstractions.Modules;

namespace DERP.ModuleDeclarations;

public sealed class CustomersModule : IModule
{
    public ModuleDefinition Definition { get; } = new("customers", "DERP.Customers", "Customers",
        "Shared customer identities, contact details and customer-owned postal addresses.", "subsystems", new("mdm", "Master Data Management"))
    {
        Resources = CustomersResources.All,
        PublicSurfaceReviewed = true,
        Operations = CustomersPublicSurface.Operations,
        Permissions = CustomersPublicSurface.Permissions,
        CliRoots = ["customer"],
        Dependencies = ["DERP.Data"]
    };
}
