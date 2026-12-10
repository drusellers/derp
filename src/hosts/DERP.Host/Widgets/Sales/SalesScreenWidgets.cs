using DERP.Web.Widgets.Customers;
using DERP.Sales;
using DERP.Web.UserInterfaceManagement;

namespace DERP.Web.Widgets.Sales;

public static class SalesScreenWidgets
{
    public static IServiceCollection AddSalesScreenWidgets(this IServiceCollection services, bool enabled = true)
    {
        services.AddSingleton(new UiFeature("sales", enabled));
        services.AddScoped<CustomerOpenOrdersInquiry>();
        services.AddScoped<CustomerOpenOrdersWidget>();
        services.AddSingleton(CustomerOpenOrdersWidget.Definition);
        services.AddSingleton(ScreenTabDefinition.Create<ICustomerContext>(CustomerScreens.Detail, "orders", "Orders",
            "ReadCustomerSalesOrders", c => c.Customer.Id, feature: "sales", order: 100,
            placements: [new(CustomerScreens.Detail, "main", CustomerOpenOrdersWidget.Definition.Key)]));
        // Opt in through a saved placement; do not change unassigned screens' code defaults.
        return services;
    }
}
