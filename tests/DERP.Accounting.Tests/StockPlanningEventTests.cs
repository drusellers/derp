using System.Text.Json;
using DERP.Abstractions;
using DERP.Abstractions.Events;
using DERP.ApplicationComposition;
using DERP.Data;
using DERP.EventManagement;
using DERP.Planning;
using DERP.Stock;
using DERP.Warehouse;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace DERP.Accounting.Tests;

public sealed partial class PurchasingAccountingTests
{
    private StockOperations EventStock() => new(source, new Actor("purchase-test"), new FixedTime(), new Allow(), EventPublisherComposition.Create(new Actor("purchase-test")));
    private async Task<EventDrainResult> DispatchStock(int max = 100)
    {
        var services = new ServiceCollection(); services.AddSingleton(source); services.AddSingleton<ICurrentActor>(new Actor("operator")); services.AddSingleton<IOperationAuthorizer>(new Allow());
        services.AddSingleton(new EventWorkerOptions { AllowedOperations = ["events.workers.run", "RecordProposalStockChange"], Concurrency = 2 }); services.AddDerpApplicationServices();
        await using var provider = services.BuildServiceProvider(validateScopes: true); await using var scope = provider.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<EventDispatcher>().Drain(new(max, 10));
    }
    private EventDbContext Events => contexts.OfType<EventDbContext>().Single();

    [Test]
    public async Task Real_stock_fact_notice_and_causal_child_are_deduplicated_advisory_and_never_refresh_or_buy()
    {
        var proposal = (await Recommend()).Single(); var evidence = proposal.EvidenceJson; var command = Guid.NewGuid();
        var movement = await EventStock().Receive(command, item.Id, warehouse.DefaultBinId, 1, Date, "Physical receipt");
        await EventStock().Receive(command, item.Id, warehouse.DefaultBinId, 1, Date, "Physical receipt");
        Assert.That(await Events.Events.CountAsync(), Is.EqualTo(1)); Assert.That(await Events.Deliveries.CountAsync(), Is.EqualTo(1));
        var dispatched = await DispatchStock(); Assert.That(dispatched.Completed, Is.EqualTo(1));
        var notice = await Planning.StockChanges.AsNoTracking().SingleAsync();
        Assert.That(notice.MovementId, Is.EqualTo(movement.Id)); Assert.That(notice.ObservedByRefreshId, Is.Null); Assert.That(notice.RecordedBy, Is.EqualTo("events-worker"));
        var detail = await Proposals().Detail(proposal.Id); Assert.That(detail.StockChanges.Unobserved, Is.EqualTo(1)); Assert.That(detail.Proposal.Quantity, Is.EqualTo(12)); Assert.That(detail.Proposal.EvidenceJson, Is.EqualTo(evidence));
        Assert.That(await Po.PurchaseOrders.CountAsync(), Is.EqualTo(1)); Assert.That(await Gl.JournalEntries.CountAsync(), Is.Zero);
        var child = await Events.Events.AsNoTracking().SingleAsync(e => e.Type == PlanningStockEvents.Recorded);
        var root = await Events.Events.AsNoTracking().SingleAsync(e => e.Type == StockEvents.Received);
        Assert.That(child.CausationId, Is.EqualTo(root.Id)); Assert.That(child.CorrelationId, Is.EqualTo(root.CorrelationId));
        var reads = new EventQueries(Events, new Allow(), new LocalEventScopeProvider(), new TrustedLocalEventResourceVisibility());
        Assert.That((await reads.GetTrace(root.Id)).Nodes.Count, Is.EqualTo(2));
        Assert.That((await reads.ListEvents(new(EntityType: "ims.inventory.item", EntityId: item.Id))).Total, Is.EqualTo(2));
        Assert.That((await DispatchStock()).Claimed, Is.Zero);
        Assert.That(await Planning.StockChanges.CountAsync(), Is.EqualTo(1));
    }

    [Test]
    public async Task Transfer_notifies_both_existing_warehouse_scopes_and_no_scope_is_a_successful_noop()
    {
        await Recommend();
        var db = contexts.OfType<WarehouseDbContext>().Single(); var other = new WarehouseFacility("Second warehouse"); db.Add(other); await db.SaveChangesAsync();
        await Proposals().Refresh(new(Guid.NewGuid(), item.Id, other.Id, Date));
        await EventStock().Receive(Guid.NewGuid(), item.Id, warehouse.DefaultBinId, 5, Date, "Initial"); await DispatchStock();
        await EventStock().Transfer(Guid.NewGuid(), item.Id, warehouse.DefaultBinId, other.DefaultBinId, 1, Date, "Transfer"); await DispatchStock();
        Assert.That(await Planning.StockChanges.CountAsync(n => n.EventType == StockEvents.Transferred), Is.EqualTo(2));
        var noScope = new WarehouseFacility("No proposal scope"); db.Add(noScope); await db.SaveChangesAsync();
        await EventStock().Receive(Guid.NewGuid(), item.Id, noScope.DefaultBinId, 1, Date, "No scope");
        var before = await Planning.StockChanges.CountAsync(); Assert.That((await DispatchStock()).Completed, Is.EqualTo(1));
        Assert.That(await Planning.StockChanges.CountAsync(), Is.EqualTo(before));
    }

    [Test]
    public async Task Delayed_old_deliveries_acknowledge_only_represented_activity_and_never_clear_a_newer_notice()
    {
        await Recommend();
        await EventStock().Receive(Guid.NewGuid(), item.Id, warehouse.DefaultBinId, 1, Date, "Old queued movement");
        var oldDelivery = await Events.Deliveries.AsNoTracking().SingleAsync();
        var refresh = new ProposalRefresh(Guid.NewGuid(), item.Id, warehouse.Id, Date); await Proposals().Refresh(refresh);
        await using (var delay = source.CreateCommand("UPDATE events.delivery SET available_at = clock_timestamp() + interval '1 hour' WHERE id = @id"))
        { delay.Parameters.AddWithValue("id", oldDelivery.Id); await delay.ExecuteNonQueryAsync(); }
        await EventStock().Receive(Guid.NewGuid(), item.Id, warehouse.DefaultBinId, 1, Date, "New movement after refresh"); await DispatchStock();
        Assert.That(await Planning.StockChanges.CountAsync(n => n.ObservedByRefreshId == null), Is.EqualTo(1));
        await using (var ready = source.CreateCommand("UPDATE events.delivery SET available_at = clock_timestamp() WHERE id = @id"))
        { ready.Parameters.AddWithValue("id", oldDelivery.Id); await ready.ExecuteNonQueryAsync(); }
        await DispatchStock();
        Assert.That(await Planning.StockChanges.CountAsync(), Is.EqualTo(2));
        Assert.That(await Planning.StockChanges.CountAsync(n => n.ObservedByRefreshId == refresh.CommandId), Is.EqualTo(1));
        Assert.That(await Planning.StockChanges.CountAsync(n => n.ObservedByRefreshId == null), Is.EqualTo(1));
        var next = new ProposalRefresh(Guid.NewGuid(), item.Id, warehouse.Id, Date); await Proposals().Refresh(next);
        Assert.That(await Planning.StockChanges.CountAsync(n => n.ObservedByRefreshId == null), Is.Zero);
        Assert.That(await Planning.StockChanges.CountAsync(n => n.ObservedByRefreshId == refresh.CommandId), Is.EqualTo(1), "Later refresh never rewrites the first retained observation.");
    }

    [Test]
    public async Task Snapshot_observation_does_not_acknowledge_a_stock_transaction_that_commits_after_refresh_snapshot()
    {
        await Recommend();
        await using var session = await StockSession.Open(source, new AuditingSaveChangesInterceptor(new FixedTime(), new Actor("purchase-test")), default);
        var movement = await EventStock().PostInTransaction(new(Guid.NewGuid(), StockMovementKind.Receipt, item.Id, null, warehouse.DefaultBinId, 1, Date, "Held transaction"), session.Inventory, session.Warehouses, session.Stock, default);
        var refresh = new ProposalRefresh(Guid.NewGuid(), item.Id, warehouse.Id, Date);
        var refreshing = Proposals().Refresh(refresh);
        // Its snapshot must predate the held publication. FK KEY SHARE waits on Stock's item lock only after Plan read its snapshot.
        var blocker = ((NpgsqlConnection)session.Stock.Database.GetDbConnection()).ProcessID;
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        while (true)
        {
            await using var wait = source.CreateCommand("SELECT EXISTS(SELECT 1 FROM pg_stat_activity WHERE datname = current_database() AND @blocker = ANY(pg_blocking_pids(pid)))");
            wait.Parameters.AddWithValue("blocker", blocker);
            if ((bool)(await wait.ExecuteScalarAsync(deadline.Token))!) break;
            await Task.Delay(10, deadline.Token);
        }
        await session.Commit(default); await refreshing; await DispatchStock();
        var notice = await Planning.StockChanges.AsNoTracking().SingleAsync();
        Assert.That(notice.MovementId, Is.EqualTo(movement.Id)); Assert.That(notice.ObservedByRefreshId, Is.Null);
        await Proposals().Refresh(new(Guid.NewGuid(), item.Id, warehouse.Id, Date));
        Assert.That((await Planning.StockChanges.AsNoTracking().SingleAsync()).ObservedByRefreshId, Is.Not.Null);
    }

    private sealed class NoDuplicatePublication : ITransactionalEventPublisher
    {
        public Task<Guid> Publish<T>(System.Data.Common.DbTransaction transaction, string eventType, EventPublication<T> publication, CancellationToken ct = default)
            => throw new AssertionException("Duplicate handler execution must not publish another child.");
    }

    [Test]
    public async Task Duplicate_consumer_invocation_retains_one_notice_and_never_republishes_a_child()
    {
        await Recommend(); await EventStock().Receive(Guid.NewGuid(), item.Id, warehouse.DefaultBinId, 1, Date, "Duplicate test"); await DispatchStock();
        var message = await Events.Events.AsNoTracking().SingleAsync(e => e.Type == StockEvents.Received);
        using var json = System.Text.Json.JsonDocument.Parse(message.Envelope);
        var fact = json.RootElement.GetProperty("data").Deserialize<StockMovementFact>(EventJson.Options)!;
        await using var connection = await source.OpenConnectionAsync(); await using var transaction = await connection.BeginTransactionAsync();
        var metadata = new EventMetadata(message.Id, message.CloudEventId, message.Source, message.Type, message.Subject, message.OccurredAt, message.PublishedAt, message.CorrelationId, message.CausationId, EventScope.Local);
        await new PlanningStockChangeHandler().Handle(new(transaction, metadata, [], new NoDuplicatePublication(), new Actor("events-worker"), new Allow(), new FixedTime()), fact, default);
        await transaction.CommitAsync(); Assert.That(await Planning.StockChanges.CountAsync(), Is.EqualTo(1)); Assert.That(await Events.Events.CountAsync(), Is.EqualTo(2));
    }

    [Test]
    public async Task Parent_business_transaction_rollback_removes_movement_envelope_entities_and_fanout_together()
    {
        await Recommend();
        await using (var session = await StockSession.Open(source, new AuditingSaveChangesInterceptor(new FixedTime(), new Actor("purchase-test")), default))
            await EventStock().PostInTransaction(new(Guid.NewGuid(), StockMovementKind.Receipt, item.Id, null, warehouse.DefaultBinId, 1, Date, "Rollback"), session.Inventory, session.Warehouses, session.Stock, default);
        Assert.That(await Stock.Movements.CountAsync(), Is.Zero); Assert.That(await Events.Events.CountAsync(), Is.Zero);
        Assert.That(await Events.Deliveries.CountAsync(), Is.Zero); Assert.That(await Events.EntityReferences.CountAsync(), Is.Zero);
        Assert.That(await Planning.StockChanges.CountAsync(), Is.Zero);
    }

    [Test]
    public async Task Events_role_runs_in_an_independent_process_without_HTTP_and_stops_on_SIGTERM()
    {
        await Recommend(); await EventStock().Receive(Guid.NewGuid(), item.Id, warehouse.DefaultBinId, 1, Date, "Independent process");
        var start = new System.Diagnostics.ProcessStartInfo("dotnet") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        start.ArgumentList.Add(typeof(DERP.Host.Runtime.HostApplication).Assembly.Location);
        start.ArgumentList.Add("run");
        start.ArgumentList.Add("--roles");
        start.ArgumentList.Add("events");
        start.Environment["ConnectionStrings__Derp"] = connectionString;
        // Keep the advertised web port occupied: background-only hosting must never bind it.
        using var occupied = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        occupied.Start();
        start.Environment["ASPNETCORE_URLS"] = "http://127.0.0.1:" + ((System.Net.IPEndPoint)occupied.LocalEndpoint).Port;
        start.Environment["Events__Worker__AllowedOperations__0"] = "events.workers.run";
        start.Environment["Events__Worker__AllowedOperations__1"] = "RecordProposalStockChange";
        start.Environment.Remove("DERP_EVENTS_WORKER_OPERATIONS");
        using var process = System.Diagnostics.Process.Start(start)!;
        var stdout = process.StandardOutput.ReadToEndAsync(); var stderr = process.StandardError.ReadToEndAsync();
        try
        {
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            while (!await Planning.StockChanges.AnyAsync(deadline.Token))
            {
                if (process.HasExited) Assert.Fail("Worker exited before handling the fact: " + await stderr + await stdout);
                await Task.Delay(30, deadline.Token);
            }
            var signal = new System.Diagnostics.ProcessStartInfo("kill") { UseShellExecute = false };
            signal.ArgumentList.Add("-TERM"); signal.ArgumentList.Add(process.Id.ToString());
            using var terminate = System.Diagnostics.Process.Start(signal)!; await terminate.WaitForExitAsync(deadline.Token);
            await process.WaitForExitAsync(deadline.Token); Assert.That(process.ExitCode, Is.Zero, await stderr);
            Assert.That(await Events.Deliveries.CountAsync(d => d.Status == "completed"), Is.EqualTo(1));
        }
        finally
        {
            if (!process.HasExited) { process.Kill(entireProcessTree: true); await process.WaitForExitAsync(); }
            await stdout; await stderr;
        }
    }

    [Test]
    public async Task Concurrent_refresh_and_consumer_converge_without_losing_or_misclassifying_the_notice()
    {
        await Recommend(); await EventStock().Receive(Guid.NewGuid(), item.Id, warehouse.DefaultBinId, 1, Date, "Race");
        var refresh = new ProposalRefresh(Guid.NewGuid(), item.Id, warehouse.Id, Date);
        await Task.WhenAll(Proposals().Refresh(refresh), DispatchStock());
        var notice = await Planning.StockChanges.AsNoTracking().SingleAsync();
        Assert.That(notice.ObservedByRefreshId, Is.EqualTo(refresh.CommandId));
    }
}
