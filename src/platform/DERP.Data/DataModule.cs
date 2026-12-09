using DERP.Abstractions.Modules;

namespace DERP.ModuleDeclarations;

public sealed class DataModule : IModule
{
    public ModuleDefinition Definition { get; } = new("data", "DERP.Data", "Data",
        "Common PostgreSQL and EF Core infrastructure, auditing and optimistic concurrency.", "platform")
    {
        PublicSurfaceReviewed = true,
        Operations = DataPublicSurface.Operations,
        Permissions = DataPublicSurface.Permissions,
        Dependencies = ["DERP.Abstractions"]
    };
}
