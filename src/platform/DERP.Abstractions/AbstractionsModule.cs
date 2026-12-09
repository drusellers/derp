using DERP.Abstractions.Modules;

namespace DERP.ModuleDeclarations;

public sealed class AbstractionsModule : IModule
{
    public ModuleDefinition Definition { get; } = new("abstractions", "DERP.Abstractions", "Abstractions",
        "Shared identity, authorization and explainable-operation contracts.", "platform")
    {
        PublicSurfaceReviewed = true,
        Operations = AbstractionsPublicSurface.Operations,
        Permissions = AbstractionsPublicSurface.Permissions,
        Dependencies = []
    };
}
