using System.Text.Json;
using DERP.Abstractions;
using DERP.Abstractions.Events;
using Microsoft.EntityFrameworkCore;

namespace DERP.EventManagement;

public sealed record EventQuery(DateTimeOffset? From = null, DateTimeOffset? To = null, string? Type = null,
    Guid? CorrelationId = null, string? EntityType = null, Guid? EntityId = null, int Limit = 50, int Offset = 0);
public sealed record DeliveryQuery(EventQuery? Events = null, Guid? SubscriptionId = null, string? Status = null, int Limit = 50, int Offset = 0);
public sealed record EventSummary(Guid Id, string Type, string Source, string? Subject, DateTimeOffset OccurredAt,
    DateTimeOffset PublishedAt, Guid CorrelationId, Guid? CausationId);
public sealed record EventPage<T>(long Total, int Limit, int Offset, IReadOnlyList<T> Items);
public sealed record EventDetail(EventSummary Event, IReadOnlyList<EventEntityReference> Entities, JsonElement? Envelope = null);
public sealed record SubscriptionSummary(Guid Id, string Key, string EventType, string ConsumerModule, bool Registered, bool Enabled, int MaxAttempts, int LeaseSeconds, Guid Revision);
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<EventFailureCategory>))]
public enum EventFailureCategory { Authorization, Contract, LeaseExpired, Cancelled, HandlerFailure }
public sealed record DeliverySummary(Guid Id, Guid EventId, Guid SubscriptionId, string Status, DateTimeOffset AvailableAt,
    int AttemptCount, int AttemptLimit, string? LeaseOwner, DateTimeOffset? LeaseExpiresAt, DateTimeOffset? CompletedAt, Guid Revision, EventFailureCategory? Failure = null);
public sealed record AttemptSummary(Guid Id, Guid DeliveryId, int AttemptNumber, string WorkerId, DateTimeOffset StartedAt, DateTimeOffset? CompletedAt, string Outcome, EventFailureCategory? Failure = null);
public sealed record EventTrace(Guid RootId, IReadOnlyList<EventSummary> Nodes, bool Truncated);
public sealed record EventMetricBucket(DateTimeOffset From, long Published);
public sealed record EventMetrics(DateTimeOffset From, DateTimeOffset To, long Published, long Completed, long Pending, long Processing, long Retrying, long DeadLetters, IReadOnlyList<EventMetricBucket> Buckets);

/// <summary>Metadata projections never fetch payloads or raw exception diagnostics. All aggregates use the same trusted SQL boundary.</summary>
public sealed class EventQueries(EventDbContext db, IOperationAuthorizer authorizer, IEventScopeProvider scope, IEventResourceVisibility resources)
{
    private readonly EventAccessBoundary access = new(db, scope, resources);
    private static readonly System.Linq.Expressions.Expression<Func<EventMessage, EventSummary>> EventProjection = e => new(e.Id, e.Type, e.Source, e.Subject, e.OccurredAt, e.PublishedAt, e.CorrelationId, e.CausationId);
    private static readonly System.Linq.Expressions.Expression<Func<EventSubscription, SubscriptionSummary>> SubscriptionProjection = s => new(s.Id, s.SubscriptionKey, s.EventType, s.ConsumerModule, s.Registered, s.Enabled, s.MaxAttempts, s.LeaseSeconds, s.Revision);
    private static readonly System.Linq.Expressions.Expression<Func<EventDelivery, DeliverySummary>> DeliveryProjection = d => new(d.Id, d.EventId, d.SubscriptionId, d.Status, d.AvailableAt, d.AttemptCount, d.AttemptLimit, d.LeaseOwner, d.LeaseExpiresAt, d.CompletedAt, d.Revision,
        d.LastError == null ? null : d.LastError == "UnauthorizedAccessException" ? EventFailureCategory.Authorization
        : d.LastError == "JsonException" || d.LastError == "EventPermanentFailureException" ? EventFailureCategory.Contract
        : d.LastError == "lease-expired" ? EventFailureCategory.LeaseExpired
        : d.LastError == "worker-stopping" || d.LastError == "execution-cancelled" ? EventFailureCategory.Cancelled : EventFailureCategory.HandlerFailure);
    public async Task<EventPage<EventSummary>> ListEvents(EventQuery query, CancellationToken ct = default)
    {
        await Require("events.history.read", ct); var rows = await Filter(query, ct);
        return new(await rows.LongCountAsync(ct), query.Limit, query.Offset,
            await rows.OrderByDescending(e => e.PublishedAt).ThenBy(e => e.Id).Skip(query.Offset).Take(query.Limit).Select(EventProjection).ToArrayAsync(ct));
    }
    public async Task<EventDetail> GetEvent(Guid id, bool includePayload = false, CancellationToken ct = default)
    {
        Id(id); await Require("events.history.read", ct);
        if (includePayload) await Require("events.payload.read", ct);
        var row = (await access.Readable(ct)).Where(e => e.Id == id);
        var summary = await row.Select(EventProjection).SingleOrDefaultAsync(ct) ?? throw new KeyNotFoundException("Event was not found.");
        var links = await db.EntityReferences.Where(r => r.EventId == id).OrderBy(r => r.EntityType).ThenBy(r => r.EntityId).Select(r => new EventEntityReference(r.EntityType, r.EntityId)).ToArrayAsync(ct);
        JsonElement? envelope = null;
        if (includePayload) { using var document = JsonDocument.Parse(await row.Select(e => e.Envelope).SingleAsync(ct)); envelope = document.RootElement.Clone(); }
        return new(summary, links, envelope);
    }
    public async Task<EventTrace> GetTrace(Guid id, int maxDepth = 8, int maxNodes = 100, CancellationToken ct = default)
    {
        Id(id); if (maxDepth is < 1 or > 16 || maxNodes is < 1 or > 200) throw new ArgumentException("Invalid causal trace bounds.");
        await Require("events.history.read", ct); var visible = await access.Readable(ct);
        var root = await visible.Where(e => e.Id == id).Select(EventProjection).SingleOrDefaultAsync(ct) ?? throw new KeyNotFoundException("Event was not found.");
        var found = new Dictionary<Guid, EventSummary> { [id] = root }; var frontier = new[] { root }; var truncated = false;
        for (var depth = 0; depth < maxDepth && frontier.Length > 0; depth++)
        {
            var ids = frontier.Select(e => e.Id).ToArray(); var parents = frontier.Where(e => e.CausationId.HasValue).Select(e => e.CausationId!.Value).ToArray();
            var known = found.Keys.ToArray();
            var next = await visible.Where(e => !known.Contains(e.Id) && (parents.Contains(e.Id) || e.CausationId != null && ids.Contains(e.CausationId.Value)))
                .OrderBy(e => e.PublishedAt).ThenBy(e => e.Id).Take(maxNodes - found.Count + 1).Select(EventProjection).ToArrayAsync(ct);
            if (next.Length > maxNodes - found.Count) { truncated = true; next = next.Take(maxNodes - found.Count).ToArray(); }
            foreach (var item in next) found.Add(item.Id, item);
            frontier = next;
            if (truncated) break;
        }
        if (!truncated && frontier.Length > 0)
        {
            var ids = frontier.Select(e => e.Id).ToArray(); var parents = frontier.Where(e => e.CausationId.HasValue).Select(e => e.CausationId!.Value).ToArray(); var known = found.Keys.ToArray();
            truncated = await visible.AnyAsync(e => !known.Contains(e.Id) && (parents.Contains(e.Id) || e.CausationId != null && ids.Contains(e.CausationId.Value)), ct);
        }
        return new(id, found.Values.OrderBy(e => e.PublishedAt).ThenBy(e => e.Id).ToArray(), truncated);
    }
    public async Task<EventPage<SubscriptionSummary>> ListSubscriptions(string? search = null, int limit = 50, int offset = 0, CancellationToken ct = default)
    {
        await Require("events.subscriptions.read", ct); Page(limit, offset); if (search?.Length > 200) throw new ArgumentException("Invalid subscription search.");
        var rows = db.Subscriptions.Where(s => search == null || s.SubscriptionKey.Contains(search));
        return new(await rows.LongCountAsync(ct), limit, offset, await rows.OrderBy(s => s.SubscriptionKey).Skip(offset).Take(limit).Select(SubscriptionProjection).ToArrayAsync(ct));
    }
    public async Task<SubscriptionSummary> GetSubscription(string idOrKey, CancellationToken ct = default)
    {
        await Require("events.subscriptions.read", ct); if (string.IsNullOrWhiteSpace(idOrKey) || idOrKey.Length > 200) throw new ArgumentException("Invalid subscription key.");
        var id = Guid.TryParse(idOrKey, out var parsed) ? parsed : Guid.Empty;
        return await db.Subscriptions.Where(s => s.Id == id || s.SubscriptionKey == idOrKey).Select(SubscriptionProjection).SingleOrDefaultAsync(ct) ?? throw new KeyNotFoundException("Subscription was not found.");
    }
    public async Task<EventPage<DeliverySummary>> ListDeliveries(DeliveryQuery query, CancellationToken ct = default)
    {
        await Require("events.deliveries.read", ct); Page(query.Limit, query.Offset); ValidateStatus(query.Status);
        var events = await Filter(query.Events ?? new(), ct);
        var rows = db.Deliveries.Where(d => events.Any(e => e.Id == d.EventId) && (query.SubscriptionId == null || d.SubscriptionId == query.SubscriptionId) && (query.Status == null || d.Status == query.Status));
        return new(await rows.LongCountAsync(ct), query.Limit, query.Offset, await rows.OrderBy(d => d.AvailableAt).ThenBy(d => d.Id).Skip(query.Offset).Take(query.Limit).Select(DeliveryProjection).ToArrayAsync(ct));
    }
    public async Task<DeliverySummary> GetDelivery(Guid id, CancellationToken ct = default)
    {
        await Require("events.deliveries.read", ct); return await (await ReadableDeliveries(ct)).Where(d => d.Id == Id(id)).Select(DeliveryProjection).SingleOrDefaultAsync(ct) ?? throw new KeyNotFoundException("Delivery was not found.");
    }
    internal Task<Dictionary<Guid, string>> DeliveryEventLabels(Guid[] eventIds, CancellationToken ct) =>
        ReadDeliveryLabels("events.history.read", eventIds, async () => await (await access.Readable(ct))
            .Where(e => eventIds.Contains(e.Id)).ToDictionaryAsync(e => e.Id, e => e.Type, ct), ct);

    internal Task<Dictionary<Guid, string>> DeliverySubscriptionLabels(Guid[] subscriptionIds, CancellationToken ct) =>
        ReadDeliveryLabels("events.subscriptions.read", subscriptionIds, () => db.Subscriptions
            .Where(s => subscriptionIds.Contains(s.Id)).ToDictionaryAsync(s => s.Id, s => s.SubscriptionKey, ct), ct);

    private async Task<Dictionary<Guid, string>> ReadDeliveryLabels(string permission, Guid[] ids,
        Func<Task<Dictionary<Guid, string>>> read, CancellationToken ct)
    {
        access.RequireLocal();
        return ids.Length > 0 && await authorizer.IsAllowed(permission, Guid.Empty, ct) ? await read() : [];
    }

    public Task<EventPage<AttemptSummary>> ListAttempts(Guid deliveryId, int limit = 50, int offset = 0, CancellationToken ct = default) =>
        ListAttempts(deliveryId, limit, offset, newestFirst: false, ct);

    internal async Task<EventPage<AttemptSummary>> ListAttempts(Guid deliveryId, int limit, int offset, bool newestFirst, CancellationToken ct)
    {
        await GetDelivery(deliveryId, ct); Page(limit, offset);
        var attempts = db.Attempts.Where(a => a.DeliveryId == deliveryId);
        var ordered = newestFirst ? attempts.OrderByDescending(a => a.AttemptNumber) : attempts.OrderBy(a => a.AttemptNumber);
        return new(await attempts.LongCountAsync(ct), limit, offset, await ordered.Skip(offset).Take(limit)
            .Select(a => new AttemptSummary(a.Id, a.DeliveryId, a.AttemptNumber, a.WorkerId, a.StartedAt, a.CompletedAt, a.Outcome,
                a.ErrorType == null ? null : a.ErrorType == "UnauthorizedAccessException" ? EventFailureCategory.Authorization
                : a.ErrorType == "JsonException" || a.ErrorType == "EventPermanentFailureException" ? EventFailureCategory.Contract
                : a.ErrorType == "lease-expired" ? EventFailureCategory.LeaseExpired
                : a.ErrorType == "worker-stopping" || a.ErrorType == "execution-cancelled" ? EventFailureCategory.Cancelled : EventFailureCategory.HandlerFailure)).ToArrayAsync(ct));
    }
    public async Task<EventMetrics> GetMetrics(EventQuery query, int bucketHours = 1, CancellationToken ct = default)
    {
        await Require("events.diagnostics.read", ct); if (bucketHours is not (1 or 6 or 24)) throw new ArgumentException("Metric buckets must be 1, 6 or 24 hours.");
        var (from, to) = Window(query); var events = await Filter(query with { From = from, To = to }, ct);
        var histogram = await events.GroupBy(e => new { Year = e.PublishedAt.UtcDateTime.Year, Month = e.PublishedAt.UtcDateTime.Month, Day = e.PublishedAt.UtcDateTime.Day, Slot = e.PublishedAt.UtcDateTime.Hour / bucketHours })
            .Select(g => new { g.Key.Year, g.Key.Month, g.Key.Day, g.Key.Slot, Count = g.LongCount() }).ToArrayAsync(ct);
        var deliveries = await db.Deliveries.Where(d => events.Any(e => e.Id == d.EventId)).GroupBy(d => d.Status).Select(g => new { Status = g.Key, Count = g.LongCount() }).ToDictionaryAsync(g => g.Status, g => g.Count, ct);
        long Count(string status) => deliveries.GetValueOrDefault(status);
        return new(from, to, histogram.Sum(b => b.Count), Count("completed"), Count("pending"), Count("processing"), Count("retrying"), Count("dead-letter"),
            histogram.Select(b => new EventMetricBucket(new DateTimeOffset(b.Year, b.Month, b.Day, b.Slot * bucketHours, 0, 0, TimeSpan.Zero), b.Count)).OrderBy(b => b.From).ToArray());
    }
    internal async Task<IQueryable<EventDelivery>> ReadableDeliveries(CancellationToken ct)
    {
        var events = await access.Readable(ct); return db.Deliveries.Where(d => events.Any(e => e.Id == d.EventId));
    }
    internal async Task Require(string permission, CancellationToken ct)
    {
        access.RequireLocal(); if (!await authorizer.IsAllowed(permission, Guid.Empty, ct)) throw new UnauthorizedAccessException("Event operation denied.");
    }
    private async Task<IQueryable<EventMessage>> Filter(EventQuery query, CancellationToken ct)
    {
        Page(query.Limit, query.Offset); var (from, to) = Window(query);
        if (query.Type?.Length > 200 || query.EntityType?.Length > 200 || (query.EntityType is null) != (query.EntityId is null) || query.EntityId == Guid.Empty || query.CorrelationId == Guid.Empty)
            throw new ArgumentException("Invalid event filters.");
        var events = await access.Readable(ct);
        return events.Where(e => e.PublishedAt >= from && e.PublishedAt < to && (query.Type == null || e.Type == query.Type) && (query.CorrelationId == null || e.CorrelationId == query.CorrelationId)
            && (query.EntityId == null || db.EntityReferences.Any(r => r.EventId == e.Id && r.EntityType == query.EntityType && r.EntityId == query.EntityId)));
    }
    private static (DateTimeOffset From, DateTimeOffset To) Window(EventQuery query)
    {
        var to = query.To ?? DateTimeOffset.UtcNow; var from = query.From ?? to.AddDays(-7);
        if (from.Offset != TimeSpan.Zero || to.Offset != TimeSpan.Zero || from >= to || to - from > TimeSpan.FromDays(31)) throw new ArgumentException("Use an increasing UTC window of at most 31 days.");
        return (from, to);
    }
    internal static void Page(int limit, int offset) { if (limit is < 1 or > 100 || offset is < 0 or > 100000) throw new ArgumentException("Invalid event page bounds."); }
    internal static Guid Id(Guid id) => id != Guid.Empty ? id : throw new ArgumentException("A nonempty UUID is required.");
    private static void ValidateStatus(string? status) { if (status is not (null or "pending" or "retrying" or "processing" or "completed" or "dead-letter")) throw new ArgumentException("Invalid delivery status."); }
}
