using DERP.Abstractions.Modules;
using DERP.EventManagement;

namespace DERP.Web.Api;

public sealed record EventControlBody(Guid CommandId, Guid ExpectedRevision, string Reason);

public static class EventApiEndpoints
{
    public static IEndpointRouteBuilder MapEventApi(this IEndpointRouteBuilder endpoints)
    {
        var api = endpoints.MapGroup("/api/events").WithTags("Events");
        api.AddEndpointFilter(async (context, next) =>
        {
            context.HttpContext.Response.Headers.CacheControl = "no-store";
            try { return await next(context); }
            catch (Npgsql.NpgsqlException) { return Results.Problem(statusCode: 503, title: "Event storage is unavailable; check deployment migrations and connectivity."); }
        });
        api.AddEndpointFilter<OperationHttpFilter>();
        Describe(api.MapGet("/catalog", async ([AsParameters] EventCatalogQuery filter, EventCatalog query, CancellationToken ct) => Ok(await query.ListEventTypes(filter, ct))), "events.catalog.list");
        Describe(api.MapGet("/catalog/{type}", async (string type, EventCatalog query, CancellationToken ct) => Ok(await query.GetEventType(type, ct))), "events.catalog.get");
        Describe(api.MapGet("/modules", async (EventCatalog query, CancellationToken ct) => Ok(await query.ListEventModules(ct))), "events.modules.list");
        Describe(api.MapGet("/modules/{key}", async (string key, EventCatalog query, CancellationToken ct) => Ok(await query.GetModuleEvents(key, ct))), "events.modules.get");
        Describe(api.MapGet("/topology", async (EventCatalog query, CancellationToken ct) => Ok(await query.GetEventTopology(ct))), "events.topology.get");
        Describe(api.MapGet("/", async ([AsParameters] EventQuery filter, EventQueries query, CancellationToken ct) => Ok(await query.ListEvents(filter, ct))), "events.history.list", "events.events");
        Describe(api.MapGet("/{id:guid}", async (Guid id, bool? includePayload, EventQueries query, CancellationToken ct) => Ok(await query.GetEvent(id, includePayload ?? false, ct))), "events.history.get", "events.events");
        Describe(api.MapGet("/{id:guid}/trace", async (Guid id, int? maxDepth, int? maxNodes, EventQueries query, CancellationToken ct) => Ok(await query.GetTrace(id, maxDepth ?? 8, maxNodes ?? 100, ct))), "events.trace.get", "events.events");
        Describe(api.MapGet("/subscriptions", async (string? search, int? limit, int? offset, EventQueries query, CancellationToken ct) => Ok(await query.ListSubscriptions(search, limit ?? 50, offset ?? 0, ct))), "events.subscriptions.list", "events.subscriptions");
        Describe(api.MapGet("/subscriptions/{id:guid}", async (Guid id, EventQueries query, CancellationToken ct) => Ok(await query.GetSubscription(id.ToString(), ct))), "events.subscriptions.get", "events.subscriptions");
        Describe(api.MapGet("/deliveries", async ([AsParameters] EventQuery filter, Guid? subscriptionId, string? status, EventQueries query, CancellationToken ct) =>
            Ok(await query.ListDeliveries(new(filter, subscriptionId, status, filter.Limit, filter.Offset), ct))), "events.deliveries.list", "events.deliveries");
        Describe(api.MapGet("/deliveries/{id:guid}", async (Guid id, EventQueries query, CancellationToken ct) => Ok(await query.GetDelivery(id, ct))), "events.deliveries.get", "events.deliveries");
        Describe(api.MapGet("/deliveries/{id:guid}/attempts", async (Guid id, int? limit, int? offset, EventQueries query, CancellationToken ct) => Ok(await query.ListAttempts(id, limit ?? 50, offset ?? 0, ct))), "events.attempts.list", "events.attempts");
        Describe(api.MapGet("/metrics", async ([AsParameters] EventQuery filter, int? bucketHours, EventQueries query, CancellationToken ct) => Ok(await query.GetMetrics(filter, bucketHours ?? 1, ct))), "events.metrics.get", "events.events");
        Describe(api.MapPost("/subscriptions/{id:guid}/enable", async (Guid id, EventControlBody body, EventOperations operations, CancellationToken ct) => Ok(await operations.Enable(new(body.CommandId, id, body.ExpectedRevision, body.Reason), ct))), "events.subscriptions.enable", "events.subscriptions", true);
        Describe(api.MapPost("/subscriptions/{id:guid}/disable", async (Guid id, EventControlBody body, EventOperations operations, CancellationToken ct) => Ok(await operations.Disable(new(body.CommandId, id, body.ExpectedRevision, body.Reason), ct))), "events.subscriptions.disable", "events.subscriptions", true);
        Describe(api.MapPost("/deliveries/{id:guid}/redrive", async (Guid id, EventControlBody body, EventOperations operations, CancellationToken ct) => Ok(await operations.Redrive(new(body.CommandId, id, body.ExpectedRevision, body.Reason), ct))), "events.deliveries.redrive", "events.deliveries", true);
        return endpoints;
    }
    private static IResult Ok<T>(T value) => Results.Ok(ApiDocument<T>.Create(value));
    private static void Describe(RouteHandlerBuilder builder, string operation, string? resource = null, bool writes = false)
    {
        builder.WithName(operation).WithSummary("Shared authorized Event Management operation: " + operation)
            .WithMetadata(new ModuleOperationAdapterMetadata("DERP.EventManagement", operation));
        if (resource is null) builder.AsPlatformEndpoint("Authorized code-only Event Management discovery; not runtime business values.");
        else builder.WithResource(resource, operation, writes ? "write" : "read");
    }
}
