using DERP.Inventory;
using DERP.Vendors;
using DERP.Warehouse;
using DERP.Web.TagHelpers;
using DERP.Web.UserInterfaceManagement;

namespace DERP.Web.Widgets.MasterRecords;

public sealed class VendorDetailsWidget : IWidgetLoader<IVendorScreenContext, Vendor>
{
    public static readonly WidgetDefinition Definition = WidgetDefinition.Create<IVendorScreenContext, Vendor, VendorDetailsWidget>(
        "purchasing.vendor-details", "Vendor details", "DERP.Vendors", "/Views/EntityRecords/Widgets/_VendorDetails.cshtml",
        "ReadVendor", ["main", "aside"], c => c.Vendor.Id, "vendors");
    public Task<Vendor> LoadAsync(IVendorScreenContext context, CancellationToken ct) { ct.ThrowIfCancellationRequested(); return Task.FromResult(context.Vendor); }
}
public sealed class ItemDetailsWidget : IWidgetLoader<IItemScreenContext, Item>
{
    public static readonly WidgetDefinition Definition = WidgetDefinition.Create<IItemScreenContext, Item, ItemDetailsWidget>(
        "inventory.item-details", "Item details", "DERP.Inventory", "/Views/EntityRecords/Widgets/_ItemDetails.cshtml",
        "ReadItem", ["main", "aside"], c => c.Item.Id, "inventory");
    public Task<Item> LoadAsync(IItemScreenContext context, CancellationToken ct) { ct.ThrowIfCancellationRequested(); return Task.FromResult(context.Item); }
}
public sealed class WarehouseDetailsWidget : IWidgetLoader<IWarehouseScreenContext, WarehouseFacility>
{
    public static readonly WidgetDefinition Definition = WidgetDefinition.Create<IWarehouseScreenContext, WarehouseFacility, WarehouseDetailsWidget>(
        "warehouse.warehouse-details", "Warehouse details", "DERP.Warehouse", "/Views/EntityRecords/Widgets/_WarehouseDetails.cshtml",
        "ReadWarehouse", ["main", "aside"], c => c.Warehouse.Id, "warehouse");
    public Task<WarehouseFacility> LoadAsync(IWarehouseScreenContext context, CancellationToken ct) { ct.ThrowIfCancellationRequested(); return Task.FromResult(context.Warehouse); }
}
public static class MasterRecordWidgets
{
    public static IServiceCollection AddMasterRecordWidgets(this IServiceCollection services)
    {
        services.AddSingleton(new UiFeature("vendors", true));
        services.AddSingleton(new UiFeature("inventory", true));
        services.AddSingleton(new UiFeature("warehouse", true));
        foreach (var key in new[] { VendorScreens.Detail, ItemScreens.Detail, WarehouseScreens.Detail })
            services.AddSingleton(new ScreenDefinition(key, ["breadcrumb", "identity", "instructional", "actions", "summary", "navigation", "main", "aside"]));
        services.AddScoped<VendorDetailsWidget>(); services.AddSingleton(VendorDetailsWidget.Definition);
        services.AddScoped<ItemDetailsWidget>(); services.AddSingleton(ItemDetailsWidget.Definition);
        services.AddScoped<ItemAvailabilityWidget>(); services.AddSingleton(ItemAvailabilityWidget.Definition);
        services.AddScoped<ItemOpenPurchaseOrdersWidget>(); services.AddSingleton(ItemOpenPurchaseOrdersWidget.Definition);
        services.AddScoped<WarehouseDetailsWidget>(); services.AddSingleton(WarehouseDetailsWidget.Definition);
        services.AddSingleton(new DefaultWidgetPlacement(VendorScreens.Detail, "main", VendorDetailsWidget.Definition.Key));
        services.AddSingleton(new DefaultWidgetPlacement(ItemScreens.Detail, "main", ItemDetailsWidget.Definition.Key));
        services.AddSingleton(ScreenTabDefinition.Create<DERP.EventManagement.IEventEntityContext>(ItemScreens.Detail, "events", "Event history", "events.history.read", c => c.EventEntityId,
            order: 50, placements: [new(ItemScreens.Detail, "main", "events.entity-history")]));
        services.AddSingleton(new DefaultWidgetPlacement(WarehouseScreens.Detail, "main", WarehouseDetailsWidget.Definition.Key));
        services.AddSingleton(ScreenTabDefinition.Create<IVendorScreenContext>(VendorScreens.Detail, "overview", "Overview", "ReadVendor", c => c.Vendor.Id, roleLayout: true));
        services.AddSingleton(ScreenTabDefinition.Create<IItemScreenContext>(ItemScreens.Detail, "overview", "Overview", "ReadItem", c => c.Item.Id, roleLayout: true));
        services.AddSingleton(ScreenTabDefinition.Create<IWarehouseScreenContext>(WarehouseScreens.Detail, "overview", "Overview", "ReadWarehouse", c => c.Warehouse.Id, roleLayout: true));
        services.AddSingleton(new RecordScreenDefinition(VendorScreens.Detail, "Vendor", "Vendors", "Vendors",
            typeof(VendorScreenContext), "ReadVendor", "vendor.detail", "/master-data/vendors/{id}",
            "/MasterData/Vendors/Index", "/MasterData/Vendors/Edit", "/ScreenLayouts/Edit"));
        services.AddSingleton(new RecordScreenDefinition(ItemScreens.Detail, "Item", "Items", "Inventory",
            typeof(ItemScreenContext), "ReadItem", "item.detail", "/master-data/items/{id}",
            "/MasterData/Items/Index", "/MasterData/Items/Edit", "/ScreenLayouts/Edit"));
        services.AddSingleton(new RecordScreenDefinition(WarehouseScreens.Detail, "Warehouse", "Warehouses", "Warehouse",
            typeof(WarehouseScreenContext), "ReadWarehouse", "warehouse.detail", "/warehouse/warehouses/{id}",
            "/Warehouse/Warehouses/Index", "/Warehouse/Warehouses/Edit", "/ScreenLayouts/Edit"));
        services.AddSingleton(new CollectionScreenDefinition(ItemScreens.List, "Items", "DERP.Inventory",
            typeof(IItemListContext), "ReadItem", "/MasterData/Items/Index", nameof(EntityScreenTemplate.List)));
        services.AddSingleton(new CollectionScreenDefinition(VendorScreens.List, "Vendors", "DERP.Vendors",
            typeof(IVendorListContext), "ReadVendor", "/MasterData/Vendors/Index", nameof(EntityScreenTemplate.List)));
        services.AddSingleton(new ScreenDefinition(ItemScreens.List, ["main"]));
        services.AddSingleton(new ScreenDefinition(VendorScreens.List, ["main"]));
        services.AddScoped<ItemListWidget>(); services.AddSingleton(ItemListWidget.Definition);
        services.AddScoped<VendorListWidget>(); services.AddSingleton(VendorListWidget.Definition);
        services.AddSingleton(new DefaultWidgetPlacement(ItemScreens.List, "main", ItemListWidget.Definition.Key));
        services.AddSingleton(new DefaultWidgetPlacement(VendorScreens.List, "main", VendorListWidget.Definition.Key));
        services.AddSingleton<RecordScreenRegistry>();
        services.AddScoped<RecordIdentityReader>();
        return services;
    }
}
