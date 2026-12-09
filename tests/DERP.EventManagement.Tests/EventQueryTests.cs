using System.Text.Json;
using DERP.Abstractions;
using DERP.Abstractions.Events;
using Microsoft.EntityFrameworkCore;

namespace DERP.EventManagement.Tests;

public sealed partial class EventPostgresTests
{
    private sealed class QueryAuthorizer(params string[] denied) : IOperationAuthorizer
    {
        public Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken cancellationToken = default) => Task.FromResult(!denied.Contains(operation));
    }
    private sealed class Visibility(EventResourceReadScope policy) : IEventResourceVisibility
    {
        public Task<EventResourceReadScope> ReadScope(CancellationToken ct = default) => Task.FromResult(policy);
    }
    private sealed class ScopeProvider(EventScope scope) : IEventScopeProvider { public EventScope Scope => scope; }
    private EventQueries Queries(EventResourceReadScope? policy = null, params string[] denied) => new(db, new QueryAuthorizer(denied), new LocalEventScopeProvider(),
        new Visibility(policy ?? new(true, true)));
    private EventOperations Operations(EventQueries? queries = null) => new(source, queries ?? Queries(), reconciler, new Actor("operator"));

    [Test]
    public async Task Resource_boundary_precedes_totals_pages_metrics_and_delivery_joins_and_payload_is_independent()
    {
        var visible = Publication(); var id = await Publish(visible); await Publish(Publication());
        var queries = Queries(new(Allowed: [new("tests.entity", visible.FactId)]), "events.payload.read");
        var page = await queries.ListEvents(new()); Assert.That(page.Total, Is.EqualTo(1)); Assert.That(page.Items.Single().Id, Is.EqualTo(id));
        Assert.That((await queries.ListDeliveries(new())).Total, Is.EqualTo(1));
        var metrics = await queries.GetMetrics(new()); Assert.That(metrics.Published, Is.EqualTo(1)); Assert.That(metrics.Pending, Is.EqualTo(1));
        Assert.That(metrics.Buckets.Sum(b => b.Published), Is.EqualTo(1));
        var detail = await queries.GetEvent(id); Assert.That(detail.Envelope, Is.Null);
        Assert.ThrowsAsync<UnauthorizedAccessException>(async () => await queries.GetEvent(id, true));
        Assert.That((await Queries().GetEvent(id, true)).Envelope!.Value.GetProperty("data").GetProperty("quantity").GetDecimal(), Is.EqualTo(12.5m));
        Assert.That(JsonSerializer.Serialize(page, EventJson.Options), Does.Not.Contain("envelope").And.Not.Contain("quantity").And.Not.Contain("leaseToken"));
        var noResources = Queries(new()); Assert.That((await noResources.ListEvents(new())).Total, Is.Zero);
        Assert.That((await noResources.ListDeliveries(new())).Total, Is.Zero); Assert.That((await noResources.GetMetrics(new())).Published, Is.Zero);
        Assert.ThrowsAsync<KeyNotFoundException>(async () => await noResources.GetEvent(id));
        Assert.ThrowsAsync<KeyNotFoundException>(async () => await noResources.GetTrace(id));
    }

    [Test]
    public async Task Every_related_entity_must_be_visible_not_just_the_subject_or_one_matching_link()
    {
        var publication = Publication(); var other = Guid.NewGuid();
        await Publish(publication with { Entities = [new("tests.entity", publication.FactId), new("tests.entity", other)] });
        Assert.That((await Queries(new(Allowed: [new("tests.entity", publication.FactId)])).ListEvents(new())).Total, Is.Zero);
        Assert.That((await Queries(new(Allowed: [new("tests.entity", publication.FactId), new("tests.entity", other)])).ListEvents(new())).Total, Is.EqualTo(1));
    }

    [Test]
    public async Task Unsupported_scope_and_denied_permissions_fail_closed_before_queries_and_invalid_windows_are_bounded()
    {
        var queries = new EventQueries(db, new QueryAuthorizer(), new ScopeProvider(new("local", Guid.NewGuid())), new Visibility(new(true, true)));
        Assert.ThrowsAsync<UnauthorizedAccessException>(async () => await queries.ListSubscriptions());
        Assert.ThrowsAsync<UnauthorizedAccessException>(async () => await queries.GetMetrics(new()));
        Assert.ThrowsAsync<UnauthorizedAccessException>(async () => await Queries(null, "events.history.read").ListEvents(new()));
        Assert.ThrowsAsync<ArgumentException>(async () => await Queries().ListEvents(new(Limit: 101)));
        Assert.ThrowsAsync<ArgumentException>(async () => await Queries().GetMetrics(new(From: DateTimeOffset.UtcNow.AddDays(-40))));
        Assert.ThrowsAsync<ArgumentException>(async () => await Queries().GetTrace(Guid.NewGuid(), maxDepth: 99));
    }

    [Test]
    public async Task Trace_uses_causation_not_correlation_and_reports_real_truncation()
    {
        var root = Publication(); var id = await Publish(root);
        var first = await Publish(Publication() with { CausationId = id, CorrelationId = root.FactId });
        var last = await Publish(Publication() with { CausationId = first, CorrelationId = root.FactId });
        await Publish(Publication() with { CorrelationId = root.FactId }); // no causal link
        var trace = await Queries().GetTrace(id); Assert.That(trace.Nodes.Select(n => n.Id), Is.EquivalentTo(new[] { id, first, last })); Assert.That(trace.Truncated, Is.False);
        Assert.That((await Queries().GetTrace(id, maxNodes: 2)).Truncated, Is.True);
        Assert.That((await Queries().GetTrace(id, maxDepth: 1)).Nodes.Count, Is.EqualTo(2));
    }

    [Test]
    public async Task Foreign_scope_rows_never_affect_counts_traces_metrics_or_queue_claims_even_with_shared_correlation()
    {
        var publication = Publication(); var local = await Publish(publication); var foreign = Guid.NewGuid();
        await using (var insert = source.CreateCommand("""
            INSERT INTO events.event (id, cloud_event_id, source, type, subject, occurred_at, correlation_id, causation_id, scope_id, tenant_id, envelope)
            SELECT @foreign, @foreign::text, source, type, subject, occurred_at, correlation_id, id, 'foreign', gen_random_uuid(),
              envelope || jsonb_build_object('id', @foreign::text, 'scopeid', 'foreign', 'causationid', id::text)
            FROM events.event WHERE id = @local;
            INSERT INTO events.entity_reference SELECT @foreign, entity_type, entity_id FROM events.entity_reference WHERE event_id = @local;
            INSERT INTO events.delivery (event_id, subscription_id, attempt_limit, attempt_count) SELECT @foreign, subscription_id, attempt_limit, 0 FROM events.delivery WHERE event_id = @local;
            """))
        { insert.Parameters.AddWithValue("foreign", foreign); insert.Parameters.AddWithValue("local", local); await insert.ExecuteNonQueryAsync(); }
        Assert.That((await Queries().ListEvents(new())).Total, Is.EqualTo(1));
        Assert.That((await Queries().ListDeliveries(new())).Total, Is.EqualTo(1));
        var metrics = await Queries().GetMetrics(new()); Assert.That(metrics.Published, Is.EqualTo(1)); Assert.That(metrics.Pending, Is.EqualTo(1));
        Assert.That((await Queries().GetTrace(local)).Nodes.Select(n => n.Id), Is.EquivalentTo(new[] { local }));
        Assert.ThrowsAsync<KeyNotFoundException>(async () => await Queries().GetEvent(foreign, true));
        var claims = await Queue().Claim("scope-worker", ["tests.fact-reader"], 100, default);
        Assert.That(claims.Select(c => c.EventId), Is.EquivalentTo(new[] { local }));
    }

    [Test]
    public async Task Enable_disable_receipts_are_atomic_idempotent_and_optimistically_fenced()
    {
        await reconciler.Reconcile(source); var subscription = await Queries().GetSubscription("tests.fact-reader"); var operations = Operations();
        var command = new EventControlCommand(Guid.NewGuid(), subscription.Id, subscription.Revision, "Maintenance pause");
        var concurrent = await Task.WhenAll(operations.Disable(command), operations.Disable(command));
        var result = concurrent[0]; Assert.That(concurrent[1], Is.EqualTo(result)); Assert.That(result.Enabled, Is.False);
        Assert.That(await operations.Disable(command), Is.EqualTo(result)); Assert.That(await db.Operations.CountAsync(), Is.EqualTo(1));
        Assert.ThrowsAsync<InvalidOperationException>(async () => await operations.Disable(command with { Reason = "changed request" }));
        Assert.ThrowsAsync<DbUpdateConcurrencyException>(async () => await operations.Enable(command with { CommandId = Guid.NewGuid() }));
        Assert.ThrowsAsync<UnauthorizedAccessException>(async () => await Operations(Queries(null, "events.subscriptions.manage")).Enable(new(Guid.NewGuid(), subscription.Id, result.Revision, "No grant")));
        await operations.Enable(new(Guid.NewGuid(), subscription.Id, result.Revision, "Resume"));
        Assert.That((await Queries().GetSubscription(subscription.Id.ToString())).Enabled, Is.True);
        Assert.That(await db.Operations.CountAsync(), Is.EqualTo(2));
        await using var delete = source.CreateCommand("DELETE FROM events.operation");
        Assert.ThrowsAsync<Npgsql.PostgresException>(async () => await delete.ExecuteNonQueryAsync());
    }

    [Test]
    public async Task Redrive_retains_identity_attempt_history_and_pause_state_and_grants_only_one_idempotent_budget()
    {
        await using var runtime = await Runtime(new() { AfterWrite = (_, _, _) => throw new EventPermanentFailureException("not public") });
        await Publish(Publication()); await Drain(runtime);
        var queries = Queries(); var delivery = (await queries.ListDeliveries(new())).Items.Single(); var operations = Operations(queries);
        var subscription = await queries.GetSubscription("tests.fact-reader");
        await operations.Disable(new(Guid.NewGuid(), subscription.Id, subscription.Revision, "Paused during incident"));
        var command = new EventControlCommand(Guid.NewGuid(), delivery.Id, delivery.Revision, "Corrected handler setup");
        var result = await operations.Redrive(command); Assert.That(result.AttemptLimit, Is.EqualTo(3));
        Assert.That(await operations.Redrive(command), Is.EqualTo(result)); Assert.That((await queries.GetSubscription("tests.fact-reader")).Enabled, Is.False);
        Assert.That(await db.Deliveries.CountAsync(), Is.EqualTo(1)); Assert.That(await db.Attempts.CountAsync(), Is.EqualTo(1));
        Assert.That((await queries.ListAttempts(delivery.Id)).Items.Single().AttemptNumber, Is.EqualTo(1));
        Assert.That((await Drain(runtime)).Claimed, Is.Zero);
        Assert.ThrowsAsync<KeyNotFoundException>(async () => await Operations(Queries(new())).Redrive(command));
        Assert.ThrowsAsync<InvalidOperationException>(async () => await operations.Redrive(command with { CommandId = Guid.NewGuid(), ExpectedRevision = result.Revision }));
        var serialized = JsonSerializer.Serialize(await queries.ListAttempts(delivery.Id), EventJson.Options);
        Assert.That(serialized, Does.Not.Contain("not public").And.Not.Contain("leaseToken").And.Not.Contain("errorMessage"));
    }
}
