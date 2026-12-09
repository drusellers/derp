using DERP.Abstractions.Modules;

namespace DERP.ModuleDeclarations;

public sealed class ConfigurationModule : IModule
{
    public ModuleDefinition Definition { get; } = new("configuration", "DERP.Configuration", "Configuration",
        "PostgreSQL-backed application configuration integrated with .NET configuration providers.", "platform")
    {
        Resources = ConfigurationResources.All,
        PublicSurfaceReviewed = true,
        Operations = ConfigurationPublicSurface.Operations,
        Permissions = ConfigurationPublicSurface.Permissions,
        CliRoots = ["config"],
        Dependencies = ["DERP.Data"]
    };
}
