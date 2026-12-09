using DERP.Abstractions.Modules;

namespace DERP.ModuleDeclarations;

public sealed class IAMModule : IModule
{
    public ModuleDefinition Definition { get; } = new("iam", "DERP.IAM", "IAM",
        "User identities and authentication-facing persistence.", "platform")
    {
        Resources = IAMResources.All,
        PublicSurfaceReviewed = true,
        Operations = IAMPublicSurface.Operations,
        Permissions = IAMPublicSurface.Permissions,
        Dependencies = ["DERP.Abstractions", "DERP.Data"]
    };
}
