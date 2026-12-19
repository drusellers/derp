using DERP.Abstractions;
using DERP.Abstractions.Events;
using DERP.UserInterfaceManagement;

namespace DERP.EventManagement;

public interface IEventWorkspaceContext
{
    EventQuery Filter { get; }
    Guid EventId { get; }
    Guid DeliveryId { get; }
    string? EventType { get; }
    string? DeliveryStatus { get; }
    bool IncludePayload { get; }
    EventCatalogQuery CatalogFilter => new(Limit: Filter.Limit, Offset: Filter.Offset);
    string? SubscriptionSearch => null;
}
public interface IEventEntityContext { string EventEntityType { get; } Guid EventEntityId { get; } }
public sealed record EventCatalogWidgetModel(EventCatalogPage Page, EventContract? Selected);
public sealed record EventSubscriptionsWidgetModel(EventPage<SubscriptionSummary> Page, bool CanManage);
public sealed record EventDeliveriesWidgetModel(EventPage<DeliverySummary> Page, EventDeliveryDetailModel? Detail = null);
public sealed record EventDeliveryDetailModel(DeliverySummary Delivery, EventPage<AttemptSummary> Attempts, bool CanRedrive, string? EventLabel, string? SubscriptionLabel);
public sealed record DeadLetterRow(DeliverySummary Delivery, string? EventLabel, string? SubscriptionLabel);
public sealed record EventDeadLettersWidgetModel(EventPage<DeadLetterRow> Page, EventQuery Filter);
public sealed record EventModulesWidgetModel(IReadOnlyList<ModuleEventSurface> Modules);
public sealed record EventTopologyWidgetModel(IReadOnlyList<EventTopologyEdge> Edges);

/// <summary>Owner-shared typed loaders; compiled host partials never fetch data.</summary>
public sealed class EventSummaryWidget(EventQueries queries, RequestDataLoader reads) : IWidgetLoader<IEventWorkspaceContext, EventMetrics>
{
    public Task<EventMetrics> LoadAsync(IEventWorkspaceContext c, CancellationToken ct) => reads.GetAsync("events.widget-metrics", c.Filter, "events.diagnostics.read", Guid.Empty, t => queries.GetMetrics(c.Filter, ct: t), ct);
}
public sealed class EventThroughputWidget(EventSummaryWidget summary) : IWidgetLoader<IEventWorkspaceContext, EventMetrics>
{ public Task<EventMetrics> LoadAsync(IEventWorkspaceContext c, CancellationToken ct) => summary.LoadAsync(c, ct); }
public sealed class EventRecentWidget(EventQueries queries) : IWidgetLoader<IEventWorkspaceContext, EventPage<EventSummary>>
{ public Task<EventPage<EventSummary>> LoadAsync(IEventWorkspaceContext c, CancellationToken ct) => queries.ListEvents(c.Filter, ct); }
public sealed class EventCatalogWidget(EventCatalog catalog) : IWidgetLoader<IEventWorkspaceContext, EventCatalogWidgetModel>
{
    public async Task<EventCatalogWidgetModel> LoadAsync(IEventWorkspaceContext c, CancellationToken ct) => c.EventType is null
        ? new(await catalog.ListEventTypes(c.CatalogFilter, ct), null)
        : new(new(0, 50, 0, []), await catalog.GetEventType(c.EventType, ct));
}
public sealed class EventModulesWidget(EventCatalog catalog) : IWidgetLoader<IEventWorkspaceContext, EventModulesWidgetModel>
{ public async Task<EventModulesWidgetModel> LoadAsync(IEventWorkspaceContext c, CancellationToken ct) => new(await catalog.ListEventModules(ct)); }
public sealed class EventTopologyWidget(EventCatalog catalog) : IWidgetLoader<IEventWorkspaceContext, EventTopologyWidgetModel>
{ public async Task<EventTopologyWidgetModel> LoadAsync(IEventWorkspaceContext c, CancellationToken ct) => new(await catalog.GetEventTopology(ct)); }
public sealed class EventSubscriptionsWidget(EventQueries queries, IOperationAuthorizer authorizer) : IWidgetLoader<IEventWorkspaceContext, EventSubscriptionsWidgetModel>
{ public async Task<EventSubscriptionsWidgetModel> LoadAsync(IEventWorkspaceContext c, CancellationToken ct) => new(await queries.ListSubscriptions(search: c.SubscriptionSearch, limit: c.Filter.Limit, offset: c.Filter.Offset, ct: ct), await authorizer.IsAllowed("events.subscriptions.manage", Guid.Empty, ct)); }
public sealed class EventDeliveriesWidget(EventQueries queries, IOperationAuthorizer authorizer) : IWidgetLoader<IEventWorkspaceContext, EventDeliveriesWidgetModel>
{
    public async Task<EventDeliveriesWidgetModel> LoadAsync(IEventWorkspaceContext c, CancellationToken ct)
    {
        if (c.DeliveryId == Guid.Empty)
            return new(await queries.ListDeliveries(new(c.Filter, Status: c.DeliveryStatus, Limit: c.Filter.Limit, Offset: c.Filter.Offset), ct));

        var delivery = await queries.GetDelivery(c.DeliveryId, ct);
        var attempts = await queries.ListAttempts(delivery.Id, limit: 50, offset: 0, newestFirst: true, ct);
        var canRedrive = delivery.Status == "dead-letter" && await authorizer.IsAllowed("events.deliveries.redrive", Guid.Empty, ct);
        var events = await queries.DeliveryEventLabels([delivery.EventId], ct);
        var subscriptions = await queries.DeliverySubscriptionLabels([delivery.SubscriptionId], ct);
        return new(new(1, 1, 0, [delivery]), new(delivery, attempts, canRedrive,
            events.GetValueOrDefault(delivery.EventId), subscriptions.GetValueOrDefault(delivery.SubscriptionId)));
    }
}
public sealed class EventDeadLettersWidget(EventQueries queries) : IWidgetLoader<IEventWorkspaceContext, EventDeadLettersWidgetModel>
{
    public async Task<EventDeadLettersWidgetModel> LoadAsync(IEventWorkspaceContext c, CancellationToken ct)
    {
        // Carry the same publication window forward when paging, even when the initial request used "now".
        var filter = c.Filter with { To = c.Filter.To ?? DateTimeOffset.UtcNow };
        var page = await queries.ListDeliveries(new(filter, Status: "dead-letter", Limit: filter.Limit, Offset: filter.Offset), ct);
        var events = await queries.DeliveryEventLabels(page.Items.Select(d => d.EventId).Distinct().ToArray(), ct);
        var subscriptions = await queries.DeliverySubscriptionLabels(page.Items.Select(d => d.SubscriptionId).Distinct().ToArray(), ct);
        return new(new(page.Total, page.Limit, page.Offset, page.Items.Select(d => new DeadLetterRow(d,
            events.GetValueOrDefault(d.EventId), subscriptions.GetValueOrDefault(d.SubscriptionId))).ToArray()), filter);
    }
}
public sealed class EventTraceWidget(EventQueries queries) : IWidgetLoader<IEventWorkspaceContext, EventTrace>
{ public Task<EventTrace> LoadAsync(IEventWorkspaceContext c, CancellationToken ct) => queries.GetTrace(c.EventId, ct: ct); }
public sealed class EventDetailWidget(EventQueries queries) : IWidgetLoader<IEventWorkspaceContext, EventDetail>
{ public Task<EventDetail> LoadAsync(IEventWorkspaceContext c, CancellationToken ct) => queries.GetEvent(c.EventId, c.IncludePayload, ct); }
public sealed class EventEntityHistoryWidget(EventQueries queries) : IWidgetLoader<IEventEntityContext, EventPage<EventSummary>>
{ public Task<EventPage<EventSummary>> LoadAsync(IEventEntityContext c, CancellationToken ct) => queries.ListEvents(
    (c is IEventWorkspaceContext workspace ? workspace.Filter : new EventQuery(Limit: 20)) with { EntityType = c.EventEntityType, EntityId = c.EventEntityId }, ct); }

/// <summary>Widget keys/ownership/contracts are shared; host contributes only compiled rendering.</summary>
public static class EventWidgets
{
    private static WidgetDefinition Workspace<T, TLoader>(string key, string title, string permission, string partial, bool needsId = false)
        where T : class where TLoader : class, IWidgetLoader<IEventWorkspaceContext, T> =>
        WidgetDefinition.Create<IEventWorkspaceContext, T, TLoader>("events." + key, title, "DERP.EventManagement", "/Views/Events/Widgets/_" + partial + ".cshtml",
            permission, ["main", "aside", "summary"], _ => Guid.Empty, "events", applicable: needsId ? c => c.EventId != Guid.Empty : null,
            usage: key is "subscriptions" or "deliveries"
                ? new WidgetUsageDefinition(WidgetInteraction.Composite, true, false, "Typed authorized reads; controls require the Events host handler, explicit confirmation and independent command permission.",
                    new("events.control", "POST /administration/events/control", "Forms are scoped to one subscription or delivery detail; never nested.", true,
                        "Stable command UUID and expected revision.", "Conflicts require reload; no silent merge or fabricated success.", "POST/redirect/GET to the appropriate event view."))
                : WidgetUsageDefinition.Display);
    public static IReadOnlyList<WidgetDefinition> All { get; } = Array.AsReadOnly<WidgetDefinition>(
    [
        Workspace<EventMetrics, EventSummaryWidget>("summary", "Event summary", "events.diagnostics.read", "Summary"),
        Workspace<EventMetrics, EventThroughputWidget>("throughput", "Event throughput", "events.diagnostics.read", "Throughput"),
        Workspace<EventPage<EventSummary>, EventRecentWidget>("recent", "Recent events", "events.history.read", "Recent"),
        Workspace<EventCatalogWidgetModel, EventCatalogWidget>("catalog", "Event contracts", "events.catalog.read", "Catalog"),
        Workspace<EventModulesWidgetModel, EventModulesWidget>("modules", "Module event surfaces", "events.catalog.read", "Modules"),
        Workspace<EventTopologyWidgetModel, EventTopologyWidget>("topology", "Configured topology", "events.topology.read", "Topology"),
        Workspace<EventSubscriptionsWidgetModel, EventSubscriptionsWidget>("subscriptions", "Subscriptions", "events.subscriptions.read", "Subscriptions"),
        Workspace<EventDeliveriesWidgetModel, EventDeliveriesWidget>("deliveries", "Deliveries", "events.deliveries.read", "Deliveries"),
        Workspace<EventDeadLettersWidgetModel, EventDeadLettersWidget>("dead-letters", "Dead letters", "events.deliveries.read", "DeadLetters"),
        Workspace<EventTrace, EventTraceWidget>("trace", "Causal trace", "events.history.read", "Trace", true),
        Workspace<EventDetail, EventDetailWidget>("detail", "Event detail", "events.history.read", "Detail", true),
        WidgetDefinition.Create<IEventEntityContext, EventPage<EventSummary>, EventEntityHistoryWidget>("events.entity-history", "Entity event history", "DERP.EventManagement", "/Views/Events/Widgets/_Recent.cshtml",
            "events.history.read", ["main", "aside"], c => c.EventEntityId, "events", applicable: c => c.EventEntityId != Guid.Empty && !string.IsNullOrWhiteSpace(c.EventEntityType), usage: WidgetUsageDefinition.Display)
    ]);
}
