using DERP.Web.TagHelpers;
using DERP.Web.UserInterfaceManagement;

namespace DERP.Web.Widgets.Customers;

public static class CustomerScreenWidgets
{
    public static IServiceCollection AddCustomerScreenWidgets(this IServiceCollection services, bool enabled = true)
    {
        services.AddSingleton(new UiFeature("customers", enabled));
        services.AddSingleton(new RecordScreenDefinition(CustomerScreens.Detail, "Customer", "Customers", "Customers",
            typeof(DERP.Web.Models.Customers.CustomerScreenContext), "ReadCustomer", "customer.detail", "/master-data/customers/{id}",
            "/MasterData/Customers/Index", "/MasterData/Customers/Edit", "/MasterData/Customers/Layout", EditorRequiresScreenKey: false));
        services.AddSingleton(new ScreenDefinition(CustomerScreens.Detail, ["breadcrumb", "identity", "instructional", "actions", "summary", "navigation", "main", "aside"]));
        services.AddSingleton(ScreenTabDefinition.Create<ICustomerContext>(CustomerScreens.Detail, "overview", "Overview",
            "ReadCustomer", c => c.Customer.Id, roleLayout: true));
        services.AddSingleton(new CollectionScreenDefinition(CustomerScreens.List, "Customers", "DERP.Customers",
            typeof(ICustomerListContext), "ReadCustomer", "/MasterData/Customers/Index", nameof(EntityScreenTemplate.List)));
        services.AddSingleton(new ScreenDefinition(CustomerScreens.List, ["main"]));
        services.AddScoped<CustomerListWidget>();
        services.AddSingleton(CustomerListWidget.Definition);
        services.AddSingleton(new DefaultWidgetPlacement(CustomerScreens.List, "main", CustomerListWidget.Definition.Key));
        services.AddScoped<CustomerDetailsWidget>();
        services.AddSingleton(CustomerDetailsWidget.Definition);
        services.AddSingleton(new DefaultWidgetPlacement(CustomerScreens.Detail, "main", CustomerDetailsWidget.Definition.Key));
        return services;
    }
}
