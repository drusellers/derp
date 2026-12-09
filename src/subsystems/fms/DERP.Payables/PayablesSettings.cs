using DERP.Abstractions.Modules;
using DERP.Payables;

namespace DERP.ModuleDeclarations;

internal static class PayablesSettings
{
    public static IReadOnlyList<ModuleSettingDefinition> All { get; } =
    [
        new("VendorFinancialSettings." + nameof(VendorFinancialSettings.DefaultTermId), "Default payment term", "UUID (payment term)",
            "Vendor payment-term default captured for new purchase orders; invoices can select an explicit term override.",
            ModuleSettingKind.Record, "Per vendor", "PREPAY when no financial settings exist",
            "Select an existing payment term. Definitions are immutable; create a new code to change a rule.",
            "Vendor → Financial settings; shared definitions in Settings → Payment terms"),
        new("VendorFinancialSettings." + nameof(VendorFinancialSettings.CreditLimit), "Supplier credit limit", "decimal (money)",
            "Credit extended by the supplier, used with exposure when evaluating credit and release.",
            ModuleSettingKind.Record, "Per vendor", "0 when no financial settings exist",
            "0–99999999999999999.99, at most two decimal places. PREPAY requires sufficient funding before release.",
            "Vendor → Financial settings")
    ];
}
