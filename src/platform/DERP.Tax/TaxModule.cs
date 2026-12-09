using DERP.Abstractions.Modules;

namespace DERP.ModuleDeclarations;

public sealed class TaxModule : IModule
{
    public ModuleDefinition Definition { get; } = new("tax", "DERP.Tax", "Tax",
        "Tax calculation contracts and a deterministic simulated tax provider.", "platform")
    {
        Settings = TaxSettings.All,
        PublicSurfaceReviewed = true,
        Operations = TaxPublicSurface.Operations,
        Permissions = TaxPublicSurface.Permissions,
        Dependencies = []
    };
}
