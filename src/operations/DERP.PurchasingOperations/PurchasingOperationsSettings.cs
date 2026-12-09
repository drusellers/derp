using DERP.Abstractions.Modules;
using DERP.ProcureToPay;

namespace DERP.ModuleDeclarations;

internal static class PurchasingOperationsSettings
{
    public static IReadOnlyList<ModuleSettingDefinition> All { get; } = PurchasePostingPolicy.Roles.Select(role =>
        new ModuleSettingDefinition(role.Key, role.Label, "string (GL account number)",
            "Posting account for the " + role.Label + " role.",
            ModuleSettingKind.Configuration, "Global / environment", "Not set",
            "Required active " + role.Type + " account. All core roles must be distinct; Cash must agree with Sales. Controls with posted activity require an explicit migration/reconciliation plan to change.",
            "Settings → Purchasing posting accounts"))
        .Concat(PurchaseInvoiceChargesPolicy.Roles.Select(role =>
            new ModuleSettingDefinition(role.Key, role.Label, "string (GL account number)",
                "Expense account for actual vendor-billed charges; not estimated freight, recoverable tax or landed cost.",
                ModuleSettingKind.Configuration, "Global / environment", "Not set",
                "Active Expense account; freight and tax use separate accounts. Needed when posting the corresponding nonzero invoice charge.",
                "Settings → Purchase invoice charges")))
        .ToArray();
}
