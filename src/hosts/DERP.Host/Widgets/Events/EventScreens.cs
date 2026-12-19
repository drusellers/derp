namespace DERP.Web.Widgets.Events;

public sealed record EventPageDefinition(string Page, string Screen, string Title, string Permission, string[] Widgets, string[] Filters, bool Navigation = true, string? Parent = null);

public static class EventScreens
{
    public const string Workspace = "events.workspace";
    public const string Catalog = "events.catalog";
    public const string Contract = "events.contract";
    public const string Modules = "events.modules";
    public const string Topology = "events.topology";
    public const string Explorer = "events.explorer";
    public const string Detail = "events.detail";
    public const string Trace = "events.trace";
    public const string Subscriptions = "events.subscriptions";
    public const string Deliveries = "events.deliveries";
    public const string Delivery = "events.delivery";
    public const string DeadLetters = "events.dead-letters";
    public const string Entities = "events.entity-history";

    private static readonly string[] HistoryFilters = ["From", "To", "Type", "CorrelationId", "EntityType", "EntityId", "Limit", "Offset"];
    public static IReadOnlyList<EventPageDefinition> Pages { get; } = Array.AsReadOnly<EventPageDefinition>(
    [
        new("/Events/Index", Workspace, "Events Administration", "events.diagnostics.read", ["summary", "throughput", "recent"], ["From", "To"]),
        new("/Events/Catalog", Catalog, "Catalog", "events.catalog.read", ["catalog"], ["Search", "Module", "Classification", "ContractStatus", "Limit", "Offset"]),
        new("/Events/Contract", Contract, "Event contract", "events.catalog.read", ["catalog"], [], false, Catalog),
        new("/Events/Modules", Modules, "Modules", "events.catalog.read", ["modules"], []),
        new("/Events/Topology", Topology, "Topology", "events.topology.read", ["topology"], []),
        new("/Events/Explorer", Explorer, "Explorer", "events.history.read", ["recent"], HistoryFilters),
        new("/Events/Detail", Detail, "Event detail", "events.history.read", ["detail"], ["IncludePayload"], false, Explorer),
        new("/Events/Trace", Trace, "Causal trace", "events.history.read", ["trace"], [], false, Explorer),
        new("/Events/Subscriptions", Subscriptions, "Subscriptions", "events.subscriptions.read", ["subscriptions"], ["Search", "Limit", "Offset"]),
        new("/Events/Deliveries", Deliveries, "Deliveries", "events.deliveries.read", ["deliveries"], [.. HistoryFilters, "Status"]),
        new("/Events/Delivery", Delivery, "Delivery detail", "events.deliveries.read", ["deliveries"], [], false, Deliveries),
        new("/Events/DeadLetters", DeadLetters, "Dead letters", "events.deliveries.read", ["dead-letters"], HistoryFilters),
        new("/Events/Entities", Entities, "Entity history", "events.history.read", ["entity-history"], ["EntityType", "EntityId", "From", "To", "Limit", "Offset"])
    ]);
    public static EventPageDefinition Get(string screen) => Pages.Single(p => p.Screen == screen);
}
