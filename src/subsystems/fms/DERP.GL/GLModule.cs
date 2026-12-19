using DERP.Abstractions.Modules;

namespace DERP.ModuleDeclarations;

public sealed class GLModule : IModule
{
    internal const string Key = "general-ledger";
    private const string Subsystem = "fms";
    internal const string QualifiedKey = Subsystem + "." + Key;

    public ModuleDefinition Definition { get; } = new(Key, "DERP.GL", "GL",
        "General Ledger accounts, journals, postings and trial balances.", "subsystems", new(Subsystem, "Financial Management System"))
    {
        Events = global::DERP.GL.JournalEvents.Definitions,
        Projections = GLProjections.All,
        Resources = GLResources.All,
        Settings = GLSettings.All,
        PublicSurfaceReviewed = true,
        BusinessCapabilities = [GLPublicSurface.TrialBalance, GLPublicSurface.PostManualJournal],
        Operations = GLPublicSurface.Operations,
        Permissions = GLPublicSurface.Permissions,
        CliRoots = ["gl"],
        Dependencies = ["DERP.Data"]
    };
}
