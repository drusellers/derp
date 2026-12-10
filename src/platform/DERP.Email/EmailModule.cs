using DERP.Abstractions.Modules;

namespace DERP.ModuleDeclarations;

public sealed class EmailModule : IModule
{
    public ModuleDefinition Definition { get; } = new("email", "DERP.Email", "Email",
        "Immediate email delivery through null, filesystem and TLS SMTP providers.", "platform")
    {
        Resources = EmailResources.All,
        Settings = EmailSettings.All,
        PublicSurfaceReviewed = true,
        Operations = EmailPublicSurface.Operations,
        Permissions = EmailPublicSurface.Permissions,
        Dependencies = ["DERP.Abstractions", "DERP.Configuration"]
    };
}
