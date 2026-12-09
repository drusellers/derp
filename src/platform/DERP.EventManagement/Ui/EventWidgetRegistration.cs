using DERP.UserInterfaceManagement;
using Microsoft.Extensions.DependencyInjection;

namespace DERP.EventManagement;

public static class EventWidgetRegistration
{
    public static IServiceCollection AddEventWidgetLoaders(this IServiceCollection services)
    {
        services.AddScoped<EventSummaryWidget>(); services.AddScoped<EventThroughputWidget>(); services.AddScoped<EventRecentWidget>();
        services.AddScoped<EventCatalogWidget>(); services.AddScoped<EventModulesWidget>(); services.AddScoped<EventTopologyWidget>();
        services.AddScoped<EventSubscriptionsWidget>(); services.AddScoped<EventDeliveriesWidget>(); services.AddScoped<EventDeadLettersWidget>();
        services.AddScoped<EventTraceWidget>(); services.AddScoped<EventDetailWidget>(); services.AddScoped<EventEntityHistoryWidget>();
        foreach (var definition in EventWidgets.All)
        {
            services.AddSingleton(definition);
            if (definition.Usage.Submission is null) continue;
            var permission = definition.Key == "events.subscriptions" ? "events.subscriptions.manage" : "events.deliveries.redrive";
            services.AddSingleton(new UiActionDefinition("events.control", "widget", definition.Key, "Confirmed event control",
                "Independent confirmed row form; registration is not execution permission.", UiActionKind.BusinessOperation, [permission], typeof(EventControlCommand),
                definition.Key == "events.subscriptions" ? "EventOperations.Enable / EventOperations.Disable" : "EventOperations.Redrive",
                "Retained command receipt and optimistic concurrency; no history deletion or payload mutation."));
        }
        return services;
    }
}
