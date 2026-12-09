using DERP.Abstractions.Resources;
using static DERP.Abstractions.Resources.DataClass;

namespace DERP.ModuleDeclarations;

/// <summary>Owner-contributed business resource definitions, independent of transport adapters.</summary>
public static class EdiIntegrationResources
{
    public static IReadOnlyList<BusinessResourceDefinition> All { get; } = Array.AsReadOnly<BusinessResourceDefinition>(
    [
        R("edi.partners", "DERP.EdiIntegration", "EDI partner agreements", DataClass.Configuration, "Enrollment, partner role and supported inbound mapping/agreement policy", "UUID; normalized partner code", ["customers.customers", "vendors.vendors"], "Security-sensitive integration setup; supported inbound 850 review creates drafts, not acceptance/posting. Outbound 850 is test-only preview."),
    ]);

    private const string Scoped = "Scope and inheritance apply; environment/command-line overrides and reload timing can differ from saved database values.";

    private static BusinessResourceDefinition R(string id, string owner, string name, DataClass kind,
        string description, string identity, string[] related, string caveats, string? parent = null) =>
        new(id, owner, name, description, kind, identity, Array.AsReadOnly(related), caveats, parent);
}
