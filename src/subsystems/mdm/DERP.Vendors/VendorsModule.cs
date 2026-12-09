using DERP.Abstractions.Modules;

namespace DERP.ModuleDeclarations;

public sealed class VendorsModule : IModule
{
    public ModuleDefinition Definition { get; } = new("vendors", "DERP.Vendors", "Vendors",
        "Shared vendor identities, contact details and active status.", "subsystems", new("mdm", "Master Data Management"))
    {
        Resources = VendorsResources.All,
        PublicSurfaceReviewed = true,
        Operations = VendorsPublicSurface.Operations,
        Permissions = VendorsPublicSurface.Permissions,
        CliRoots = ["vendor"],
        Dependencies = ["DERP.Data"]
    };
}
