using DERP.Web.UiComposition;

namespace DERP.Web.Widgets.Customers;

public static class CustomerScreenWidgets
{
    public static IServiceCollection AddCustomerScreenWidgets(this IServiceCollection services, bool enabled = true)
    {
        services.AddSingleton(new UiFeature("customers", enabled));
        services.AddSingleton(new ScreenDefinition(ScreenKeys.CustomerDetail, ["breadcrumb", "identity", "actions", "summary", "navigation", "main", "aside"]));
        services.AddSingleton(ScreenTabDefinition.Create<ICustomerContext>(ScreenKeys.CustomerDetail, "overview", "Overview",
            "ReadCustomer", c => c.Customer.Id, roleLayout: true));
        services.AddScoped<CustomerDetailsWidget>();
        services.AddSingleton(CustomerDetailsWidget.Definition);
        services.AddSingleton(new DefaultWidgetPlacement(ScreenKeys.CustomerDetail, "main", CustomerDetailsWidget.Definition.Key));
        return services;
    }
}
