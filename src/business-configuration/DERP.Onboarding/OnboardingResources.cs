using DERP.Abstractions.Resources;
using static DERP.Abstractions.Resources.DataClass;

namespace DERP.ModuleDeclarations;

/// <summary>Owner-contributed business resource definitions, independent of transport adapters.</summary>
public static class OnboardingResources
{
    public static IReadOnlyList<BusinessResourceDefinition> All { get; } = Array.AsReadOnly<BusinessResourceDefinition>(
    [
        R("onboarding.definitions", "DERP.Onboarding", "Onboarding definitions", DataClass.Configuration, "Published module/task definitions", "Module/section/item IDs and versions", [], "Code-owned definitions, not a generic workflow editor."),
        R("onboarding.binding", "DERP.Onboarding", "Local company binding", DataClass.Configuration, "Explicit database/company binding", "Database binding and company UUID", [], "No inferred company or automatic company creation."),
        R("onboarding.progress", "DERP.Onboarding", "Company onboarding", Transaction, "Snapshotted tasks, progress, entries, attachments, verification and operation history", "Company/onboarding/item/command UUIDs", ["onboarding.definitions", "onboarding.binding"], "Tracks decisions and evidence; does not apply operational configuration."),
    ]);

    private const string Scoped = "Scope and inheritance apply; environment/command-line overrides and reload timing can differ from saved database values.";

    private static BusinessResourceDefinition R(string id, string owner, string name, DataClass kind,
        string description, string identity, string[] related, string caveats, string? parent = null) =>
        new(id, owner, name, description, kind, identity, Array.AsReadOnly(related), caveats, parent);
}
