using DERP.Abstractions.Modules;

namespace DERP.ModuleDeclarations;

public sealed class ProcessesModule : IModule
{
    public ModuleDefinition Definition { get; } = new("processes", "DERP.Processes", "Processes",
        "Optional typed guided-process definitions, discovery and fact-based learning evaluation; no business execution or persistence.", "processes")
    {
        Settings = ProcessesSettings.All,
        PublicSurfaceReviewed = true,
        Operations = ProcessesPublicSurface.Operations,
        Permissions = ProcessesPublicSurface.Permissions,
        Dependencies = []
    };
}
