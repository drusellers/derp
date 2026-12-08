using DERP.Web.UserInterfaceManagement;

namespace DERP.Web.Widgets.Customers;

public static class CustomerScreenWidgets
{
    public static IServiceCollection AddCustomerScreenWidgets(this IServiceCollection services, bool enabled = true)
    {
        services.AddSingleton(new UiFeature("customers", enabled));
        services.AddSingleton(new RecordScreenDefinition(ScreenKeys.CustomerDetail, "Customer", "Customers", "Customers",
            typeof(DERP.Web.Models.Customers.CustomerScreenContext), "ReadCustomer", "customer.detail", "/master-data/customers/{id}",
            "/MasterData/Customers/Index", "/MasterData/Customers/Edit", "/MasterData/Customers/Layout"));
        services.AddSingleton(new ScreenDefinition(ScreenKeys.CustomerDetail, ["breadcrumb", "identity", "instructional", "actions", "summary", "navigation", "main", "aside"]));
        services.AddSingleton(ScreenTabDefinition.Create<ICustomerContext>(ScreenKeys.CustomerDetail, "overview", "Overview",
            "ReadCustomer", c => c.Customer.Id, roleLayout: true));
        services.AddScoped<CustomerDetailsWidget>();
        services.AddSingleton(CustomerDetailsWidget.Definition);
        services.AddSingleton(new DefaultWidgetPlacement(ScreenKeys.CustomerDetail, "main", CustomerDetailsWidget.Definition.Key));
        return services;
    }
}
