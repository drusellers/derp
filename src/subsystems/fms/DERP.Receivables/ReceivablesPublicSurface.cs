using DERP.Abstractions.Modules;

namespace DERP.ModuleDeclarations;

/// <summary>Explicit code-owned application methods and legacy authorization mappings. Never invokes or discovers handlers.</summary>
public static class ReceivablesPublicSurface
{
    public static IReadOnlyList<ModuleOperationDefinition> Operations { get; } = Array.AsReadOnly<ModuleOperationDefinition>(
    [
        ModuleOperation.ForMethod(typeof(global::DERP.Receivables.CustomerTermsInquiry), "fms.receivables.customer-terms-inquiry.get", "Get",
            "Get through DERP.Receivables.CustomerTermsInquiry. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Query, nameof(global::DERP.Receivables.CustomerTermsInquiry.Get),
            [typeof(global::System.Guid), typeof(global::System.Threading.CancellationToken)]),
    ]);
    public static IReadOnlyList<ModulePermissionDefinition> Permissions { get; } = Array.AsReadOnly<ModulePermissionDefinition>(
    [
        new("fms.receivables.permissions.read-customer-financial-settings", "Resource authorization operation ReadCustomerFinancialSettings; evaluated by the owning service.", "ReadCustomerFinancialSettings"),
    ]);
}
