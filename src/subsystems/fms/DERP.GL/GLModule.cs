using DERP.Abstractions.Modules;

namespace DERP.ModuleDeclarations;

public sealed class GLModule : IModule
{
    public ModuleDefinition Definition { get; } = new("general-ledger", "DERP.GL", "GL",
        "General Ledger accounts, journals, postings and trial balances.", "subsystems", new("fms", "Financial Management System"))
    {
        Events = global::DERP.GL.JournalEvents.Definitions,
        Projections = GLProjections.All,
        Resources = GLResources.All,
        Settings = GLSettings.All,
        PublicSurfaceReviewed = true,
        BusinessCapabilities = [GLPublicSurface.TrialBalance],
        Operations = GLPublicSurface.Operations,
        Permissions = GLPublicSurface.Permissions,
        CliRoots = ["gl"],
        Dependencies = ["DERP.Data"]
    };
}
