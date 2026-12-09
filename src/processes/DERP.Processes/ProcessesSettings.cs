using DERP.Abstractions.Modules;

namespace DERP.ModuleDeclarations;

internal static class ProcessesSettings
{
    public static IReadOnlyList<ModuleSettingDefinition> All { get; } =
    [
        new("Processes:Enabled", "Guided processes enabled", "boolean",
            "Show optional learning workflows and instructional presentation; normal business screens and commands remain independent.",
            ModuleSettingKind.Configuration, "Global / environment", "false",
            "true or false. Enabling presentation never grants business permissions.", "Deployment configuration / Configuration store"),
        new("Processes:LearningMode", "Learning mode", "LearningMode",
            "Choose how much guided learning presentation is available.",
            ModuleSettingKind.Configuration, "Global / environment", "Assisted",
            "Guided, Assisted or Independent; Independent hides process presentation even when enabled. Unrecognized input falls back to Assisted.",
            "Deployment configuration / Configuration store")
    ];
}
