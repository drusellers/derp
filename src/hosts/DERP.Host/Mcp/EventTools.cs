using System.ComponentModel;
using DERP.EventManagement;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace DERP.Web.Mcp;

[McpServerToolType, McpToolOwner("DERP.EventManagement")]
public sealed class EventTools(EventCatalog catalog, EventQueries queries)
{
    [McpServerTool(Name = "list_event_types", ReadOnly = true, OpenWorld = false, UseStructuredContent = true), Description("Bounded code-owned event contracts. Metadata is not permission to publish or execute.")]
    public Task<EventCatalogPage> Types(EventCatalogQuery? filter = null, CancellationToken ct = default) => Run(() => catalog.ListEventTypes(filter ?? new(), ct));
    [McpServerTool(Name = "get_event_type", ReadOnly = true, OpenWorld = false, UseStructuredContent = true), Description("Inspect one registered versioned event contract/schema, not business payloads.")]
    public Task<EventContract> Type(string type, CancellationToken ct = default) => Run(() => catalog.GetEventType(type, ct));
    [McpServerTool(Name = "list_event_modules", ReadOnly = true, OpenWorld = false, UseStructuredContent = true), Description("Declared module event surfaces, including empty ones.")]
    public Task<IReadOnlyList<ModuleEventSurface>> Modules(CancellationToken ct = default) => Run(() => catalog.ListEventModules(ct));
    [McpServerTool(Name = "get_module_events", ReadOnly = true, OpenWorld = false, UseStructuredContent = true), Description("Declared publishers/consumers for one module.")]
    public Task<ModuleEventSurface> Module(string key, CancellationToken ct = default) => Run(() => catalog.GetModuleEvents(key, ct));
    [McpServerTool(Name = "get_event_topology", ReadOnly = true, OpenWorld = false, UseStructuredContent = true), Description("Configured relationships, not runtime propagation.")]
    public Task<IReadOnlyList<EventTopologyEdge>> Topology(CancellationToken ct = default) => Run(() => catalog.GetEventTopology(ct));
    [McpServerTool(Name = "list_events", ReadOnly = true, OpenWorld = false, UseStructuredContent = true), Description("Scoped and resource-authorized metadata; maximum 31-day window. No payloads.")]
    public Task<EventPage<EventSummary>> Events(EventQuery? filter = null, CancellationToken ct = default) => Run(() => queries.ListEvents(filter ?? new(), ct));
    [McpServerTool(Name = "get_event", ReadOnly = true, OpenWorld = false, UseStructuredContent = true), Description("Authorized event detail; includePayload requires independent events.payload.read. Does not publish/edit anything.")]
    public Task<EventDetail> Event(Guid id, bool includePayload = false, CancellationToken ct = default) => Run(() => queries.GetEvent(id, includePayload, ct));
    [McpServerTool(Name = "get_event_trace", ReadOnly = true, OpenWorld = false, UseStructuredContent = true), Description("Bounded causal traversal, not a correlation-equality search.")]
    public Task<EventTrace> Trace(Guid id, int maxDepth = 8, int maxNodes = 100, CancellationToken ct = default) => Run(() => queries.GetTrace(id, maxDepth, maxNodes, ct));
    [McpServerTool(Name = "list_event_subscriptions", ReadOnly = true, OpenWorld = false, UseStructuredContent = true), Description("Inspect code identities and enabled/available state; never enables/disables.")]
    public Task<EventPage<SubscriptionSummary>> Subscriptions(string? search = null, int limit = 50, int offset = 0, CancellationToken ct = default) => Run(() => queries.ListSubscriptions(search, limit, offset, ct));
    [McpServerTool(Name = "get_event_subscription", ReadOnly = true, OpenWorld = false, UseStructuredContent = true), Description("Resolve a subscription UUID or stable key.")]
    public Task<SubscriptionSummary> Subscription(string idOrKey, CancellationToken ct = default) => Run(() => queries.GetSubscription(idOrKey, ct));
    [McpServerTool(Name = "list_event_deliveries", ReadOnly = true, OpenWorld = false, UseStructuredContent = true), Description("Scoped delivery metadata, no lease capability tokens or raw exception messages.")]
    public Task<EventPage<DeliverySummary>> Deliveries(DeliveryQuery? filter = null, CancellationToken ct = default) => Run(() => queries.ListDeliveries(filter ?? new(), ct));
    [McpServerTool(Name = "get_event_delivery", ReadOnly = true, OpenWorld = false, UseStructuredContent = true), Description("Read one resource-authorized delivery.")]
    public Task<DeliverySummary> Delivery(Guid id, CancellationToken ct = default) => Run(() => queries.GetDelivery(id, ct));
    [McpServerTool(Name = "list_event_delivery_attempts", ReadOnly = true, OpenWorld = false, UseStructuredContent = true), Description("Retained lifetime outcomes only; no raw diagnostics or payloads.")]
    public Task<EventPage<AttemptSummary>> Attempts(Guid deliveryId, int limit = 50, int offset = 0, CancellationToken ct = default) => Run(() => queries.ListAttempts(deliveryId, limit, offset, ct));
    [McpServerTool(Name = "get_event_metrics", ReadOnly = true, OpenWorld = false, UseStructuredContent = true), Description("Bounded scoped/resource-authorized counts and throughput buckets.")]
    public Task<EventMetrics> Metrics(EventQuery? filter = null, int bucketHours = 1, CancellationToken ct = default) => Run(() => queries.GetMetrics(filter ?? new(), bucketHours, ct));
    private static async Task<T> Run<T>(Func<Task<T>> action)
    {
        try { return await action(); }
        catch (UnauthorizedAccessException) { throw new McpException("Event inspection denied."); }
        catch (KeyNotFoundException) { throw new McpException("Event resource was not found."); }
        catch (ArgumentException) { throw new McpException("Invalid event inspection bounds or filters."); }
        catch (Exception) { throw new McpException("Event inspection is unavailable; check deployment readiness."); }
    }
}
