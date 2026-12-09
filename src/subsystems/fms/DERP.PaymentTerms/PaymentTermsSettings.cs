using DERP.Abstractions.Modules;
using DERP.PaymentTerms;

namespace DERP.ModuleDeclarations;

internal static class PaymentTermsSettings
{
    public static IReadOnlyList<ModuleSettingDefinition> All { get; } =
    [
        new("PaymentTerm." + nameof(PaymentTerm.Code), "Term code", "string",
            "Shared business code selected by customer/vendor financial settings and document term overrides.",
            ModuleSettingKind.Record, "Per payment-term definition", "Explicit selection; PREPAY is seeded",
            "Unique normalized uppercase code, at most 50 ASCII letters/digits/hyphens/underscores, starting with a letter or digit. Immutable after creation.",
            "Settings → Payment terms"),
        new("PaymentTerm." + nameof(PaymentTerm.Description), "Description", "string",
            "Business explanation of the payment rule.",
            ModuleSettingKind.Record, "Per payment-term definition", "Explicit value required",
            "Nonblank, at most 200 characters. Define a new code rather than editing an existing term.",
            "Settings → Payment terms"),
        new("PaymentTerm." + nameof(PaymentTerm.Kind), "Payment rule", "PaymentTermKind",
            "Prepay requires payment before release; NetDays calculates a due date relative to invoice date.",
            ModuleSettingKind.Record, "Per payment-term definition", "Explicit selection",
            "Prepay or NetDays. Definitions are immutable and retained.",
            "Settings → Payment terms"),
        new("PaymentTerm." + nameof(PaymentTerm.Days), "Net days", "integer",
            "Calendar days added to invoice date for a NetDays term.",
            ModuleSettingKind.Record, "Per payment-term definition", "0",
            "0–3650; Prepay must use 0. Definitions are immutable and retained.",
            "Settings → Payment terms")
    ];
}
