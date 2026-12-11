using DERP.Abstractions.Resources;
using static DERP.Abstractions.Resources.DataClass;

namespace DERP.ModuleDeclarations;

/// <summary>Owner-contributed business resource definitions, independent of transport adapters.</summary>
public static class EdiIntegrationResources
{
    public static IReadOnlyList<BusinessResourceDefinition> All { get; } = Array.AsReadOnly<BusinessResourceDefinition>(
    [
        R("edi.documents", "DERP.EdiIntegration", "EDI documents", Transaction, "Original interchanges and receipt diagnostics", "Receipt UUID; SHA-256 physical content hash", ["edi.partners"], "Original bytes and receipt provenance are immutable. Identical retransmissions are retained separately."),
        R("edi.transactions", "DERP.EdiIntegration", "EDI transactions", Transaction, "ST/SE identities, reviewed processing state and resulting Sales order linkage", "UUID; document UUID + ordinal", ["edi.documents", "edi.partners"], "Envelope controls are not globally unique business identities.", "edi.documents"),
        R("edi.processing-attempts", "DERP.EdiIntegration", "EDI processing history", Transaction, "Retained transaction inspection and processing attempts", "UUID; transaction UUID + attempt number", ["edi.transactions"], "Completed attempts are immutable. Explicit actor-bound review is required before creating or associating a draft.", "edi.transactions"),
        R("edi.partner-item-references", "DERP.EdiIntegration", "Partner item cross-references", DataClass.Configuration, "Exact VP/BP/UP/VN identifiers mapped to retained inventory identities", "UUID; partner + qualifier + exact external identifier", ["edi.partners", "inventory.items"], "Versioned audited configuration; deactivate rather than delete. Conflicting supplied identifiers block processing.", "edi.partners"),
        R("edi.partner-location-references", "DERP.EdiIntegration", "Partner location cross-references", DataClass.Configuration, "Ship-to and bill-to identifiers mapped to existing customer-owned addresses", "UUID; partner + role + qualifier + exact external identifier", ["edi.partners", "customers.addresses"], "Composite restrictive address ownership FKs; no invented addresses or discarded postal conflicts.", "edi.partners"),
        R("edi.partners", "DERP.EdiIntegration", "EDI partner agreements", DataClass.Configuration, "Enrollment, partner role and supported inbound mapping/agreement policy", "UUID; normalized partner code", ["customers.customers", "vendors.vendors"], "Security-sensitive integration setup; supported inbound 850 review creates drafts, not acceptance/posting. Outbound 850 is test-only preview."),
    ]);

    private const string Scoped = "Scope and inheritance apply; environment/command-line overrides and reload timing can differ from saved database values.";

    private static BusinessResourceDefinition R(string id, string owner, string name, DataClass kind,
        string description, string identity, string[] related, string caveats, string? parent = null) =>
        new(id, owner, name, description, kind, identity, Array.AsReadOnly(related), caveats, parent);
}
