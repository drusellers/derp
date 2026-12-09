using DERP.Abstractions;
using DERP.Abstractions.Events;
using DERP.Migrations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace DERP.EventManagement.Tests;

[TestFixture, NonParallelizable]
public sealed partial class EventPostgresTests
{
    private string database = null!, adminConnection = null!;
    private NpgsqlDataSource source = null!;
    private EventDbContext db = null!;
    private EventRegistry registry = null!;
    private EventRegistryReconciler reconciler = null!;
    private ITransactionalEventPublisher publisher = null!;
    private sealed record Actor(string ActorId) : ICurrentActor;

    [SetUp]
    public async Task SetUp()
    {
        var connection = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("DERP_TEST_POSTGRES_CONNECTION_STRING")
            ?? ModuleContexts.DesignTimeConnection) { Database = "postgres" };
        adminConnection = connection.ConnectionString;
        database = "derp_events_test_" + Guid.NewGuid().ToString("N");
        await using (var admin = new NpgsqlConnection(adminConnection))
        {
            await admin.OpenAsync();
            await using var create = new NpgsqlCommand($"CREATE DATABASE \"{database}\"", admin);
            await create.ExecuteNonQueryAsync();
        }
        connection.Database = database;
        source = NpgsqlDataSource.Create(connection.ConnectionString);
        db = new(ModuleContexts.Options<EventDbContext>(EventDbContext.Schema, connection.ConnectionString));
        await db.Database.MigrateAsync();
        await using (var business = source.CreateCommand("CREATE TABLE public.business_fact (id uuid PRIMARY KEY, description text NOT NULL)"))
            await business.ExecuteNonQueryAsync();
        registry = EventRegistryTests.Registry(); reconciler = new(registry);
        publisher = new PostgresEventPublisherFactory(registry, reconciler, new Actor("event-tests"), new LocalEventScopeProvider())
            .ForModule<EventRegistryTests.Producer>();
    }
    [TearDown]
    public async Task TearDown()
    {
        if (db is not null) await db.DisposeAsync();
        if (source is not null) await source.DisposeAsync();
        if (database is null) return;
        await using var admin = new NpgsqlConnection(adminConnection); await admin.OpenAsync();
        await using var drop = new NpgsqlCommand($"DROP DATABASE \"{database}\" WITH (FORCE)", admin); await drop.ExecuteNonQueryAsync();
    }
    private static EventPublication<EventRegistryTests.Fact> Publication(Guid? id = null)
    {
        var factId = id ?? Guid.NewGuid();
        return new(factId, new(factId, 12.5m), DateTimeOffset.UtcNow, Entities: [new("tests.entity", factId)]);
    }
    private async Task<Guid> Publish(EventPublication<EventRegistryTests.Fact> publication)
    {
        await using var connection = await source.OpenConnectionAsync(); await using var transaction = await connection.BeginTransactionAsync();
        var id = await publisher.Publish(transaction, EventRegistryTests.FactType, publication);
        await transaction.CommitAsync(); return id;
    }
    private async Task<long> Scalar(string sql)
    {
        await using var command = source.CreateCommand(sql); return (long)(await command.ExecuteScalarAsync())!;
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Business_fact_envelope_references_and_paused_inclusive_fanout_share_the_callers_commit(bool commit)
    {
        var publication = Publication();
        await using (var connection = await source.OpenConnectionAsync())
        await using (var transaction = await connection.BeginTransactionAsync())
        {
            await using var business = new NpgsqlCommand("INSERT INTO public.business_fact VALUES (@id, 'a business fact')", connection, transaction);
            business.Parameters.AddWithValue("id", publication.FactId); await business.ExecuteNonQueryAsync();
            await publisher.Publish(transaction, EventRegistryTests.FactType, publication);
            if (commit) await transaction.CommitAsync(); else await transaction.RollbackAsync();
        }
        var expected = commit ? 1 : 0;
        Assert.That(await Scalar("SELECT count(*) FROM public.business_fact"), Is.EqualTo(expected));
        Assert.That(await db.Events.CountAsync(), Is.EqualTo(expected));
        Assert.That(await db.Deliveries.CountAsync(), Is.EqualTo(expected));
        Assert.That(await db.EntityReferences.CountAsync(), Is.EqualTo(expected));
        Assert.That(await db.RegistryState.CountAsync(), Is.EqualTo(expected));
        if (commit)
        {
            Assert.That((await db.Events.SingleAsync()).PublishedTransaction, Is.GreaterThan(0UL));
            Assert.That((await db.Deliveries.SingleAsync()).AttemptLimit, Is.EqualTo(5));
        }
    }

    [Test]
    public async Task Identical_publication_replay_never_duplicates_envelopes_references_or_deliveries_and_conflicting_facts_are_rejected()
    {
        var publication = Publication(); var id = await Publish(publication);
        Assert.That(await Publish(publication), Is.EqualTo(id));
        Assert.That(await db.Events.CountAsync(), Is.EqualTo(1));
        Assert.That(await db.EntityReferences.CountAsync(), Is.EqualTo(1));
        Assert.That(await db.Deliveries.CountAsync(), Is.EqualTo(1));
        Assert.ThrowsAsync<InvalidOperationException>(async () => await Publish(publication with { Data = publication.Data with { Quantity = 100 } }));
        Assert.That(await db.Deliveries.CountAsync(), Is.EqualTo(1));
    }

    [Test]
    public async Task Pausing_does_not_lose_new_deliveries_and_reconciliation_never_reenables_the_subscription()
    {
        await reconciler.Reconcile(source);
        await using (var pause = source.CreateCommand("UPDATE events.subscription SET enabled = false")) await pause.ExecuteNonQueryAsync();
        await reconciler.Reconcile(source);
        await Publish(Publication());
        Assert.That((await db.Subscriptions.SingleAsync()).Enabled, Is.False);
        Assert.That((await db.Deliveries.SingleAsync()).Status, Is.EqualTo("pending"));
    }

    [Test]
    public async Task Caller_transaction_must_still_be_active_and_never_silently_falls_back_to_autocommit()
    {
        await using var connection = await source.OpenConnectionAsync(); await using var transaction = await connection.BeginTransactionAsync();
        await transaction.CommitAsync();
        Assert.ThrowsAsync<InvalidOperationException>(async () => await publisher.Publish(transaction, EventRegistryTests.FactType, Publication()));
        Assert.That(await db.Events.CountAsync(), Is.Zero);
    }

    [Test]
    public async Task Envelope_and_entity_history_are_protected_against_update_delete_and_truncate()
    {
        await Publish(Publication());
        foreach (var sql in new[] { "UPDATE events.event SET subject = 'changed'", "DELETE FROM events.event", "TRUNCATE events.event CASCADE",
            "UPDATE events.entity_reference SET entity_type = 'other.entity'", "DELETE FROM events.entity_reference", "TRUNCATE events.entity_reference" })
        {
            await using var command = source.CreateCommand(sql);
            var error = Assert.ThrowsAsync<PostgresException>(async () => await command.ExecuteNonQueryAsync());
            Assert.That(error!.SqlState, Is.EqualTo("23514"));
        }
        Assert.That(await db.Events.CountAsync(), Is.EqualTo(1));
    }

    [Test]
    public async Task Incompatible_code_registry_cannot_replace_the_same_manifest_generation_or_publish_through_it()
    {
        await reconciler.Reconcile(source);
        var oldConsumer = new EventRegistryTests.Consumer();
        var incompatible = new EventRegistry([new EventRegistryTests.Producer(), new EventRegistryTests.Consumer
        {
            Definition = oldConsumer.Definition with { Events = [ModuleEvent.Consumes<EventRegistryTests.Fact, EventRegistryTests.Handler>(EventRegistryTests.FactType, "tests.fact-reader", maxAttempts: 6)] }
        }]);
        Assert.ThrowsAsync<InvalidOperationException>(async () => await new EventRegistryReconciler(incompatible).Reconcile(source));
        var other = new PostgresEventPublisherFactory(incompatible, new(incompatible), new Actor("event-tests"), new LocalEventScopeProvider())
            .ForModule<EventRegistryTests.Producer>();
        await using var connection = await source.OpenConnectionAsync(); await using var transaction = await connection.BeginTransactionAsync();
        Assert.ThrowsAsync<InvalidOperationException>(async () => await other.Publish(transaction, EventRegistryTests.FactType, Publication()));
        await transaction.RollbackAsync(); Assert.That(await db.Events.CountAsync(), Is.Zero);
    }

    [Test]
    public async Task Concurrent_identical_publishers_bootstrap_once_and_fan_out_only_once()
    {
        var publication = Publication();
        var ids = await Task.WhenAll(Publish(publication), Publish(publication));
        Assert.That(ids[0], Is.EqualTo(ids[1]));
        Assert.That(await db.Events.CountAsync(), Is.EqualTo(1));
        Assert.That(await db.Deliveries.CountAsync(), Is.EqualTo(1));
        Assert.That(await db.RegistryState.CountAsync(), Is.EqualTo(1));
    }

    [Test]
    public async Task Stale_serializable_publishers_cannot_accept_an_old_registry_snapshot_after_deployment()
    {
        await reconciler.Reconcile(source);
        await using var connection = await source.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        await using (var snapshot = new NpgsqlCommand("SELECT fingerprint FROM events.registry_state WHERE id = 1", connection, transaction))
            await snapshot.ExecuteScalarAsync();
        await using (var upgrade = source.CreateCommand("UPDATE events.registry_state SET manifest_version = 2, fingerprint = repeat('a', 64)"))
            await upgrade.ExecuteNonQueryAsync();
        var error = Assert.ThrowsAsync<PostgresException>(async () => await publisher.Publish(transaction, EventRegistryTests.FactType, Publication()));
        Assert.That(error!.SqlState, Is.EqualTo("40001"));
        await transaction.RollbackAsync();
        Assert.That(await db.Events.CountAsync(), Is.Zero);
    }

    [Test]
    public async Task Additive_event_migration_preserves_preexisting_business_tables_and_seeds_no_business_facts()
    {
        await db.GetService<IMigrator>().MigrateAsync("0");
        await using (var seed = source.CreateCommand("INSERT INTO public.business_fact VALUES (gen_random_uuid(), 'retained')"))
            await seed.ExecuteNonQueryAsync();
        await db.Database.MigrateAsync();
        Assert.That(await Scalar("SELECT count(*) FROM public.business_fact"), Is.EqualTo(1));
        Assert.That(await db.Events.CountAsync(), Is.Zero);
        Assert.That(await db.Deliveries.CountAsync(), Is.Zero);
    }

    [Test]
    public async Task Migration_sql_is_idempotent_and_down_refuses_to_discard_retained_facts()
    {
        var script = db.GetService<IMigrator>().GenerateScript(options: MigrationsSqlGenerationOptions.Idempotent);
        await using (var apply = source.CreateCommand(script)) await apply.ExecuteNonQueryAsync();
        await Publish(Publication());
        Assert.ThrowsAsync<PostgresException>(async () => await db.GetService<IMigrator>().MigrateAsync("0"));
        Assert.That(await db.Events.CountAsync(), Is.EqualTo(1));
    }
}
