using DERP.Abstractions.Modules;
using DERP.EdiIntegration;

namespace DERP.ModuleDeclarations;

internal static class EdiIntegrationSettings
{
    public static IReadOnlyList<ModuleSettingDefinition> All { get; } = new[]
    {
        (nameof(PartnerAgreement.LocalQualifier), "Local qualifier", "Local interchange identifier qualifier.", "Exactly 2 printable non-space ASCII characters."),
        (nameof(PartnerAgreement.LocalInterchangeId), "Local interchange ID", "Our interchange identity in the X12 envelope.", "1–15 printable non-space ASCII characters."),
        (nameof(PartnerAgreement.LocalApplicationId), "Local application ID", "Our application identity in the functional group.", "2–15 printable non-space ASCII characters."),
        (nameof(PartnerAgreement.RemoteQualifier), "Remote qualifier", "Trading partner's interchange identifier qualifier.", "Exactly 2 printable non-space ASCII characters."),
        (nameof(PartnerAgreement.RemoteInterchangeId), "Remote interchange ID", "Trading partner's interchange identity.", "1–15 printable non-space ASCII characters."),
        (nameof(PartnerAgreement.RemoteApplicationId), "Remote application ID", "Trading partner's application identity.", "2–15 printable non-space ASCII characters."),
        (nameof(PartnerAgreement.InterchangeVersion), "Interchange version", "Required X12 interchange version for this agreement.", "Exactly 5 digits, 00401 or later."),
        (nameof(PartnerAgreement.GroupVersion), "Group version", "Required X12 functional-group version for this agreement.", "Nonblank, at most 30 characters.")
    }.Select(row => new ModuleSettingDefinition("PartnerAgreement." + row.Item1, row.Item2, "string", row.Item3,
        ModuleSettingKind.Record, "Per trading partner", "Explicit agreement required", row.Item4, "EDI → Trading partners"))
        .Concat(new ModuleSettingDefinition[]
        {
            new("PartnerAgreement." + nameof(PartnerAgreement.UsageIndicator), "Usage indicator", "string (X12 usage)",
                "Distinguish test, production and information envelopes; this field does not enable unsupported production transport.",
                ModuleSettingKind.Record, "Per trading partner", "T in a new agreement",
                "T, P or I. Outbound purchase-order export remains test-only preview.", "EDI → Trading partners"),
            new("PartnerAgreement." + nameof(PartnerAgreement.TransactionSets), "Enabled transaction sets", "string array",
                "Transaction-set allowlist checked against the agreement, not a promise of implemented ERP document mappings.",
                ModuleSettingKind.Record, "Per trading partner", "Explicit agreement required",
                "1–100 three-digit transaction-set codes; actual import/export support is separately limited.", "EDI → Trading partners"),
            new("PartnerItemReference." + nameof(PartnerItemReference.Qualifier), "Item reference qualifier", "X12 qualifier", "Exact product identifier kind, never a fuzzy item search.", ModuleSettingKind.Record,
                "Per partner/external identifier", "Explicit selection", "VP, BP, UP or VN only.", "EDI → Trading partner → Item cross-references"),
            new("PartnerItemReference." + nameof(PartnerItemReference.ExternalIdentifier), "External item identifier", "string", "Partner's exact case-sensitive product identity.", ModuleSettingKind.Record,
                "Per partner/qualifier", "Explicit identifier required", "Exact printable ASCII, 1–48 characters; case/spaces are preserved and identity cannot be reassigned.", "EDI → Trading partner → Item cross-references"),
            new("PartnerItemReference." + nameof(PartnerItemReference.ItemId), "Mapped inventory item", "UUID", "Existing inventory identity for a supplied identifier.", ModuleSettingKind.Record,
                "Per partner/qualifier/external identifier", "Explicit existing item required", "Restrictive FK; all known supplied pairs must agree. No automatic item creation.", "EDI → Trading partner → Item cross-references"),
            new("PartnerItemReference." + nameof(PartnerItemReference.IsActive), "Item mapping active", "boolean", "Enable exact mapping; inactive explicit mappings suppress VP fallback.", ModuleSettingKind.Record,
                "Per item mapping", "Explicit selection", "Version checked; deactivate rather than delete. Fresh processing review required.", "EDI → Trading partner → Item cross-references"),
            new("PartnerLocationReference." + nameof(PartnerLocationReference.LocationRole), "Location reference role", "X12 role", "Ship-to or bill-to customer address role.", ModuleSettingKind.Record,
                "Per partner/qualifier/external identifier", "Explicit selection", "ST or BT; role is part of immutable mapping identity.", "EDI → Trading partner → Location cross-references"),
            new("PartnerLocationReference." + nameof(PartnerLocationReference.Qualifier), "Location qualifier", "X12 qualifier", "Exact external location identification scheme.", ModuleSettingKind.Record,
                "Per partner/location role", "Explicit qualifier required", "One or two uppercase alphanumeric characters, for example 92.", "EDI → Trading partner → Location cross-references"),
            new("PartnerLocationReference." + nameof(PartnerLocationReference.ExternalIdentifier), "External location identifier", "string", "Partner's exact location identity.", ModuleSettingKind.Record,
                "Per partner/role/qualifier", "Explicit identifier required", "Exact printable ASCII, 1–80 characters; case/spaces are preserved and identity cannot be reassigned.", "EDI → Trading partner → Location cross-references"),
            new("PartnerLocationReference." + nameof(PartnerLocationReference.ShipToId), "Mapped ship-to", "UUID", "Existing active ship-to address of the enrolled customer.", ModuleSettingKind.Record,
                "Per ST reference", "Explicit existing address required", "Composite customer ownership FK; no invented addresses or conflicting supplied postal instructions.", "EDI → Trading partner → Location cross-references"),
            new("PartnerLocationReference." + nameof(PartnerLocationReference.BillToId), "Mapped bill-to", "UUID", "Existing active bill-to address of the enrolled customer.", ModuleSettingKind.Record,
                "Per BT reference", "Explicit existing address required", "Composite customer ownership FK; reviewed snapshots commit through Sales.", "EDI → Trading partner → Location cross-references"),
            new("PartnerLocationReference." + nameof(PartnerLocationReference.IsActive), "Location mapping active", "boolean", "Enable exact location resolution.", ModuleSettingKind.Record,
                "Per location mapping", "Explicit selection", "Version checked; deactivate rather than delete. Mapping/address changes invalidate review.", "EDI → Trading partner → Location cross-references"),
            new("PartnerEnrollment." + nameof(PartnerEnrollment.IsActive), "Partner active", "boolean",
                "Enable the saved trading-partner enrollment for supported operations; retain inactive partners for history.",
                ModuleSettingKind.Record, "Per trading partner", "Explicit selection",
                "true or false. Deactivate rather than delete; role/customer/vendor links retain their own validation.", "EDI → Trading partners")
        }).ToArray();
}
