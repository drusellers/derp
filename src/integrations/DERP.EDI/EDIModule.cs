using DERP.Abstractions.Modules;

namespace DERP.ModuleDeclarations;

public sealed class EDIModule : IModule
{
    public ModuleDefinition Definition { get; } = new("edi", "DERP.EDI", "EDI",
        "Generic X12 text reading, writing, envelope validation and trading-partner profiles.", "integrations")
    {
        PublicSurfaceReviewed = true,
        Operations = EDIPublicSurface.Operations,
        Permissions = EDIPublicSurface.Permissions,
        CliRoots = ["edi"],
        Dependencies = []
    };
}
