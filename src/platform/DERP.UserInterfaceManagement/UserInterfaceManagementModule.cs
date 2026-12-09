using DERP.Abstractions.Modules;

namespace DERP.ModuleDeclarations;

public sealed class UserInterfaceManagementModule : IModule
{
    public ModuleDefinition Definition { get; } = new("user-interface-management", "DERP.UserInterfaceManagement", "UserInterfaceManagement",
        "User interface management: code-owned capability registries, addressing, composition metadata, audited layouts and workspace navigation.", "platform")
    {
        PublicSurfaceReviewed = true,
        Operations = UserInterfaceManagementPublicSurface.Operations,
        Permissions = UserInterfaceManagementPublicSurface.Permissions,
        Dependencies = ["DERP.Data"]
    };
}
