using DERP.Abstractions.Modules;

namespace DERP.ModuleDeclarations;

/// <summary>Explicit code-owned application methods and legacy authorization mappings. Never invokes or discovers handlers.</summary>
public static class PurchasingPublicSurface
{
    internal static BusinessCapabilityDefinition ViewIncomingPurchaseOrders { get; } = new(
        new("pms.purchasing.view-incoming-purchase-orders"), "View incoming purchase orders",
        "See outstanding purchase quantities and expected arrivals for an item.");

    public static ModuleOperationDefinition ReadItemOpenPurchaseOrders { get; } =
        ModuleOperation.ForMethod(typeof(global::DERP.Purchasing.ItemOpenPurchaseOrdersInquiry), "pms.purchasing.item-open-purchase-orders-inquiry.read",
            "Read Item Open Purchase Orders", "Read authorized expected purchase arrivals for an item.",
            ModuleOperationKind.Query, nameof(global::DERP.Purchasing.ItemOpenPurchaseOrdersInquiry.Read), [typeof(Guid), typeof(CancellationToken)])
            with { BusinessCapabilityId = ViewIncomingPurchaseOrders.Id };

    public static IReadOnlyList<ModuleOperationDefinition> Operations { get; } = Array.AsReadOnly<ModuleOperationDefinition>(
    [ReadItemOpenPurchaseOrders]);
    public static IReadOnlyList<ModulePermissionDefinition> Permissions { get; } = Array.AsReadOnly<ModulePermissionDefinition>(
    [

    ]);
}
