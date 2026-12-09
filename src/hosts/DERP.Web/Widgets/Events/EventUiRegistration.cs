using System.Text.Json;
using DERP.EventManagement;
using DERP.Web.UserInterfaceManagement;

namespace DERP.Web.Widgets.Events;

public sealed record EventUiControl(string Operation, Guid TargetId, Guid Revision);
[System.Text.Json.Serialization.JsonUnmappedMemberHandling(System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow)]
public sealed class EventWorkspaceArguments;
public sealed class EventWorkspaceContextAdapter : IScreenContextAdapter, IEventWorkspaceContext
{
    public string Key => "event-workspace";
    public EventQuery Filter => new(); public Guid EventId => Guid.Empty; public Guid DeliveryId => Guid.Empty;
    public string? EventType => null; public string? DeliveryStatus => null; public bool IncludePayload => false;
    public Task<ResolvedScreenContext> ResolveAsync(JsonElement arguments, CancellationToken ct)
    { ct.ThrowIfCancellationRequested(); return Task.FromResult(new ResolvedScreenContext(this, Guid.Empty)); }
}
public static class EventUiRegistration
{
    public static IServiceCollection AddEventWidgets(this IServiceCollection services)
    {
        services.AddEventWidgetLoaders(); services.AddSingleton(new UiFeature("events", true));
        foreach (var page in EventScreens.Pages)
        {
            services.AddSingleton(new ScreenDefinition(page.Screen, ["summary", "main", "aside"]));
            foreach (var (widget, order) in page.Widgets.Select((widget, order) => (widget, order)))
                services.AddSingleton(new DefaultWidgetPlacement(page.Screen, "main", "events." + widget, order));
            if (page.Navigation)
                services.AddSingleton(new ScreenAddressDefinition(page.Screen, "page:/Pages" + page.Page + ".cshtml", page.Title, "DERP.EventManagement",
                    "Authorized Event Management screen; not event sourcing or accounting.", new PageTarget(page.Page), "event-workspace", [], page.Permission, "events"));
        }
        services.AddSingleton(new ScreenContextDefinition("event-workspace", typeof(EventWorkspaceArguments), [new("event-workspace", typeof(IEventWorkspaceContext))]));
        services.AddScoped<IScreenContextAdapter, EventWorkspaceContextAdapter>();
        return services;
    }
}
