using DERP.Abstractions.Resources;
using static DERP.Abstractions.Resources.DataClass;

namespace DERP.ModuleDeclarations;

/// <summary>Owner-contributed business resource definitions, independent of transport adapters.</summary>
public static class LlmResources
{
    public static IReadOnlyList<BusinessResourceDefinition> All { get; } = Array.AsReadOnly<BusinessResourceDefinition>(
    [
        R("llm.connections", "DERP.Llm", "LLM connections", DataClass.Configuration, "Provider endpoints and credential configuration", "Provider + environment scope", [], Scoped + " Security-sensitive; no credential export capability."),
        R("llm.catalog", "DERP.Llm", "Provider/model reference catalog", Master, "Synchronized external model metadata and estimated prices", "Provider ID + model ID", [], "Explicit refresh, not arbitrary master CRUD; presence is not approval or account access."),
        R("llm.approvals", "DERP.Llm", "LLM approvals", DataClass.Configuration, "Environment-specific approved models and policy overrides", "Environment/provider/endpoint/model", ["llm.catalog", "llm.connections"], "Approval is not runtime readiness or a permission claim."),
        R("llm.profiles", "DERP.Llm", "LLM profiles and defaults", DataClass.Configuration, "Named System One/Two model selections and environment defaults", "Profile UUID; environment/name", ["llm.approvals"], "Revoked/incompatible selections remain visible but invalid; no inference/billing workflow is implied."),
    ]);

    private const string Scoped = "Scope and inheritance apply; environment/command-line overrides and reload timing can differ from saved database values.";

    private static BusinessResourceDefinition R(string id, string owner, string name, DataClass kind,
        string description, string identity, string[] related, string caveats, string? parent = null) =>
        new(id, owner, name, description, kind, identity, Array.AsReadOnly(related), caveats, parent);
}
