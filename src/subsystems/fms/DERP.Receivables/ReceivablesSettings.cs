using DERP.Abstractions.Modules;
using DERP.Receivables;

namespace DERP.ModuleDeclarations;

internal static class ReceivablesSettings
{
    public static IReadOnlyList<ModuleSettingDefinition> All { get; } =
    [
        new("CustomerFinancialSettings." + nameof(CustomerFinancialSettings.DefaultTermId), "Default payment term", "UUID (payment term)",
            "Customer payment-term default captured for new sales orders; invoices can select an explicit term override.",
            ModuleSettingKind.Record, "Per customer", "PREPAY when no financial settings exist",
            "Select an existing payment term. Definitions are immutable; create a new code to change a rule.",
            "Customer → Financial settings; shared definitions in Settings → Payment terms"),
        new("CustomerFinancialSettings." + nameof(CustomerFinancialSettings.CreditLimit), "Customer credit limit", "decimal (money)",
            "Credit extended to the customer, used with exposure when evaluating credit and release.",
            ModuleSettingKind.Record, "Per customer", "0 when no financial settings exist",
            "0–99999999999999999.99, at most two decimal places. PREPAY requires sufficient funding before release.",
            "Customer → Financial settings")
    ];
}
