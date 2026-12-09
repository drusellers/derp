using DERP.Abstractions.Modules;

namespace DERP.ModuleDeclarations;

/// <summary>Explicit code-owned application methods and legacy authorization mappings. Never invokes or discovers handlers.</summary>
public static class SalesPublicSurface
{
    public static IReadOnlyList<ModuleOperationDefinition> Operations { get; } = Array.AsReadOnly<ModuleOperationDefinition>(
    [
        ModuleOperation.ForMethod(typeof(global::DERP.Sales.CustomerOpenOrdersInquiry), "oms.sales.customer-open-orders-inquiry.get", "Get",
            "Get through DERP.Sales.CustomerOpenOrdersInquiry. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Query, nameof(global::DERP.Sales.CustomerOpenOrdersInquiry.Get),
            [typeof(global::System.Guid), typeof(global::System.Threading.CancellationToken)]),
    ]);
    public static IReadOnlyList<ModulePermissionDefinition> Permissions { get; } = Array.AsReadOnly<ModulePermissionDefinition>(
    [
        new("oms.sales.permissions.read-customer-sales-orders", "Resource authorization operation ReadCustomerSalesOrders; evaluated by the owning service.", "ReadCustomerSalesOrders"),
    ]);
}
