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
            new("PartnerEnrollment." + nameof(PartnerEnrollment.IsActive), "Partner active", "boolean",
                "Enable the saved trading-partner enrollment for supported operations; retain inactive partners for history.",
                ModuleSettingKind.Record, "Per trading partner", "Explicit selection",
                "true or false. Deactivate rather than delete; role/customer/vendor links retain their own validation.", "EDI → Trading partners")
        }).ToArray();
}
