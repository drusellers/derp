using DERP.Web.Widgets.Customers;
using DERP.Web.UserInterfaceManagement;
using DERP.Receivables;

namespace DERP.Web.Widgets.Receivables;

public static class ReceivablesScreenWidgets
{
    public static IServiceCollection AddReceivablesScreenWidgets(this IServiceCollection services, bool enabled = true)
    {
        services.AddSingleton(new UiFeature("receivables", enabled));
        services.AddScoped<CustomerTermsInquiry>();
        services.AddScoped<CustomerTermsWidget>();
        services.AddSingleton(CustomerTermsWidget.Definition);
        services.AddSingleton(new DefaultWidgetPlacement(CustomerScreens.Detail, "main", CustomerTermsWidget.Definition.Key, 100));
        return services;
    }
}
