using DERP.Abstractions.Modules;

namespace DERP.ModuleDeclarations;

public sealed class LlmModule : IModule
{
    public ModuleDefinition Definition { get; } = new("llm", "DERP.Llm", "Llm",
        "LLM provider catalogs, approved model policies, profiles and connection settings.", "platform")
    {
        Resources = LlmResources.All,
        Settings = LlmSettings.All,
        PublicSurfaceReviewed = true,
        Operations = LlmPublicSurface.Operations,
        Permissions = LlmPublicSurface.Permissions,
        CliRoots = ["llm"],
        Dependencies = ["DERP.Abstractions", "DERP.Configuration", "DERP.Data"]
    };
}
