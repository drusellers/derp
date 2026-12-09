using DERP.Web.Pages.Settings;
using DERP.Web.Widgets.Customers;
using DERP.Web.TagHelpers;

namespace DERP.Web.UserInterfaceManagement;

public static class UiCapabilityRegistration
{
    public static IServiceCollection AddUiCapabilities(this IServiceCollection services)
    {
        services.AddSingleton(new ScreenAddressDefinition(SettingsScreens.SalesPosting, "page:/Pages/Settings/SalesPosting.cshtml",
            "Sales posting accounts", "DERP.SalesOperations", "Choose accounts for customer invoice and receipt posting.",
            new PageTarget("/Settings/SalesPosting"), "host-settings", [], "ReadConfiguration"));
        services.AddSingleton<ScreenAddressDefinition>(s =>
        {
            var record = s.GetRequiredService<RecordScreenRegistry>().Find(CustomerScreens.Detail)!;
            return new(record.Key, "mvc:Customers.Detail", record.Name, "DERP.Customers", "Review a customer and related inquiries.",
                new NamedRouteTarget(record.RouteName), "customer", [new("customerId", "id")], record.ReadPermission, "customers");
        });
        services.AddSingleton(new ScreenContextDefinition("customer", typeof(CustomerContextArguments), [new("customer", typeof(ICustomerContext))]));
        services.AddSingleton(new ScreenContextDefinition("host-settings", typeof(SettingsContextArguments), [new("host-settings", typeof(ISettingsScreenContext))]));
        foreach (var template in Enum.GetValues<EntityScreenTemplate>())
            services.AddSingleton(new ScreenTemplateDefinition(template.ToString().ToLowerInvariant(), template.ToString(), "Existing " + template + " screen anatomy."));
        services.AddScoped<CustomerContextAdapter>();
        services.AddScoped<IScreenContextAdapter>(s => s.GetRequiredService<CustomerContextAdapter>());
        services.AddScoped<IScreenContextAdapter, SettingsContextAdapter>();
        services.AddScoped<IScreenRouteAdapter, ScreenRouteAdapter>();
        services.AddSingleton<ScreenContextRegistry>();
        services.AddSingleton<UiTargetRegistry>();
        services.AddSingleton<UiCapabilityRegistry>();
        services.AddHostedService<UiRegistryValidationService>();
        services.AddScoped<ScreenAddressResolver>();
        services.AddScoped<UiCapabilityQueries>();
        services.AddScoped<UiTargetIdentity>();
        return services.AddPilotUiTargets();
    }
}
