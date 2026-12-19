using DERP.Abstractions;
using DERP.Abstractions.Events;
using DERP.Abstractions.Runtime;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace DERP.EventManagement.Tests;

public sealed partial class EventPostgresTests
{
    public sealed record EffectNotice(Guid EntityId) : IIntegrationEvent;
    private const string EffectType = "derp.tests.effect-recorded.v1";
    public sealed class Behavior
    {
        public Func<EventContext, EventRegistryTests.Fact, CancellationToken, Task> AfterWrite { get; set; } = (_, _, _) => Task.CompletedTask;
    }
    public sealed class EffectHandler(ICurrentActor actor, IOperationAuthorizer authorizer, Behavior behavior) : IEventHandler<EventRegistryTests.Fact>
    {
        public async Task Handle(EventContext context, EventRegistryTests.Fact data, CancellationToken ct)
        {
            if (!await context.Authorizer.IsAllowed("tests.effect.write", data.EntityId, ct)
                || !await authorizer.IsAllowed("tests.effect.write", data.EntityId, ct)) throw new UnauthorizedAccessException("No effect grant.");
            Assert.That(actor.ActorId, Is.EqualTo(context.Actor.ActorId), "Handler service dependencies must use the consumer, not the originating user.");
            var transaction = (NpgsqlTransaction)context.Transaction;
            await using var write = new NpgsqlCommand("INSERT INTO public.consumer_effect VALUES (@id, @actor) ON CONFLICT DO NOTHING", transaction.Connection, transaction);
            write.Parameters.AddWithValue("id", context.Event.Id); write.Parameters.AddWithValue("actor", actor.ActorId); await write.ExecuteNonQueryAsync(ct);
            await context.Publisher.Publish<EffectNotice>(transaction, EffectType, new(data.EntityId, new EffectNotice(data.EntityId), DateTimeOffset.UtcNow, Entities: [new("tests.entity", data.EntityId)]), ct);
            await behavior.AfterWrite(context, data, ct);
        }
    }
    private sealed class DeliveryLogger : ILogger<EventConsumerExecutor>
    {
        public List<(string Message, Dictionary<string, object?> Fields)> Warnings { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel level) => level == LogLevel.Warning;
        public void Log<TState>(LogLevel level, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (IsEnabled(level) && state is IEnumerable<KeyValuePair<string, object?>> fields)
                Warnings.Add((formatter(state, exception), fields.ToDictionary()));
        }
    }

    private async Task<ServiceProvider> Runtime(Behavior? behavior = null, bool enabled = true, bool effectGrant = true, int maxAttempts = 2,
        ILogger<EventConsumerExecutor>? logger = null)
    {
        await using (var create = source.CreateCommand("CREATE TABLE public.consumer_effect (event_id uuid PRIMARY KEY, actor text NOT NULL)")) await create.ExecuteNonQueryAsync();
        var consumer = new EventRegistryTests.Consumer();
        registry = new([new EventRegistryTests.Producer(), new EventRegistryTests.Consumer { Definition = consumer.Definition with
        {
            Events = [ModuleEvent.Consumes<EventRegistryTests.Fact, EffectHandler>(EventRegistryTests.FactType, "tests.fact-reader", maxAttempts, leaseSeconds: 1),
                ModuleEvent.Publishes<EffectNotice>(EffectType, "Effect recorded", "A committed test consumer effect.", "tests.entity", ["tests.entity"])]
        } }]);
        reconciler = new(registry);
        publisher = new PostgresEventPublisherFactory(registry, reconciler, new Actor("originating-user"), new LocalEventScopeProvider()).ForModule<EventRegistryTests.Producer>();
        var services = new ServiceCollection(); services.AddSingleton(source);
        services.AddSingleton(behavior ?? new());
        services.AddSingleton(new EventWorkerOptions { AllowedOperations = [.. enabled ? new[] { "events.workers.run" } : [], .. effectGrant ? new[] { "tests.effect.write" } : []],
            RetryBaseDelay = TimeSpan.FromMilliseconds(10), RetryMaxDelay = TimeSpan.FromMilliseconds(20) });
        services.AddScoped<ICurrentActor>(p => (ICurrentActor?)p.GetRequiredService<EventExecutionIdentity>().Principal ?? new Actor("human-host-user"));
        services.AddScoped<IOperationAuthorizer>(p => p.GetRequiredService<EventExecutionIdentity>().Principal ?? p.GetRequiredService<EventWorkerPrincipal>());
        services.AddDerpEventManagement(registry);
        if (logger is not null) services.AddSingleton(logger);
        return services.BuildServiceProvider(validateScopes: true);
    }
    private static async Task<EventDrainResult> Drain(ServiceProvider provider, int maximum = 1, CancellationToken ct = default)
    {
        await using var scope = provider.CreateAsyncScope(); return await scope.ServiceProvider.GetRequiredService<EventDispatcher>().Drain(new(maximum, 10), ct);
    }
    private EventDeliveryQueue Queue() => new(source, reconciler);
    private async Task MakeDue() { await using var command = source.CreateCommand("UPDATE events.delivery SET available_at = clock_timestamp() - interval '1 second' WHERE status = 'retrying'"); await command.ExecuteNonQueryAsync(); }
    private async Task Expire() { await using var command = source.CreateCommand("UPDATE events.delivery SET lease_expires_at = clock_timestamp() - interval '1 second' WHERE status = 'processing'"); await command.ExecuteNonQueryAsync(); }

    [Test]
    public async Task Consumer_effect_child_event_causation_attempt_and_completion_commit_as_one_transaction()
    {
        OperationAttribution? observed = null;
        await using var runtime = await Runtime(new()
        {
            AfterWrite = (_, _, _) => { observed = OperationExecution.Current; return Task.CompletedTask; }
        });
        var original = await Publish(Publication());
        var module = new DERP.ModuleDeclarations.EventManagementModule().Definition;
        using var origin = OperationExecution.BeginOrigin(OperationInterface.Cli, OperationHost.Cli);
        using var drain = OperationExecution.BeginOperation(module.QualifiedKey, module.Operations.Single(o => o.Id == "events.drain"));

        var result = await Drain(runtime);
        Assert.That(result.Completed, Is.EqualTo(1));
        Assert.That(observed, Is.EqualTo(new OperationAttribution(null, null, null, OperationInterface.Event, OperationHost.Cli)));
        Assert.That(OperationExecution.Current.OperationId, Is.EqualTo("events.drain"));
        Assert.That(await Scalar("SELECT count(*) FROM public.consumer_effect"), Is.EqualTo(1));
        var child = await db.Events.AsNoTracking().SingleAsync(e => e.Type == EffectType);
        var parent = await db.Events.AsNoTracking().SingleAsync(e => e.Id == original);
        Assert.That(child.CausationId, Is.EqualTo(parent.Id)); Assert.That(child.CorrelationId, Is.EqualTo(parent.CorrelationId));
        Assert.That((await db.Deliveries.AsNoTracking().SingleAsync()).Status, Is.EqualTo("completed"));
        Assert.That((await db.Attempts.AsNoTracking().SingleAsync()).Outcome, Is.EqualTo("completed"));
        Assert.That((await Drain(runtime)).Claimed, Is.Zero);
    }

    [Test]
    public async Task Failed_handler_rolls_back_business_and_outgoing_events_then_retries_to_a_retained_dead_letter_budget()
    {
        await using var runtime = await Runtime(new() { AfterWrite = (_, _, _) => throw new InvalidOperationException("sensitive business payload secret") });
        await Publish(Publication()); Assert.That((await Drain(runtime)).Failed, Is.EqualTo(1));
        Assert.That(await Scalar("SELECT count(*) FROM public.consumer_effect"), Is.Zero);
        Assert.That(await db.Events.CountAsync(), Is.EqualTo(1));
        Assert.That((await db.Deliveries.AsNoTracking().SingleAsync()).Status, Is.EqualTo("retrying"));
        await MakeDue(); Assert.That((await Drain(runtime)).Failed, Is.EqualTo(1));
        var delivery = await db.Deliveries.AsNoTracking().SingleAsync();
        Assert.That(delivery.Status, Is.EqualTo("dead-letter")); Assert.That(delivery.AttemptCount, Is.EqualTo(2));
        Assert.That(delivery.LastError, Is.EqualTo("InvalidOperationException"));
        Assert.That(await db.Attempts.CountAsync(a => a.Outcome == "failed"), Is.EqualTo(2));
        Assert.That((await Drain(runtime)).Claimed, Is.Zero);
    }

    [Test]
    public async Task Missing_business_grant_is_permanent_even_when_the_worker_is_enabled()
    {
        var logger = new DeliveryLogger();
        await using var runtime = await Runtime(effectGrant: false, logger: logger); await Publish(Publication());
        Assert.That((await Drain(runtime)).Failed, Is.EqualTo(1));
        var delivery = await db.Deliveries.AsNoTracking().SingleAsync();
        Assert.That(delivery.Status, Is.EqualTo("dead-letter"));
        Assert.That(await Scalar("SELECT count(*) FROM public.consumer_effect"), Is.Zero);
        var warning = logger.Warnings.Single();
        Assert.That(warning.Fields["EventType"], Is.EqualTo(EventRegistryTests.FactType));
        Assert.That(warning.Message, Is.EqualTo($"Delivery {delivery.Id} for {EventRegistryTests.FactType} attempt 1 did not complete (UnauthorizedAccessException)."));
    }

    [Test]
    public async Task Default_disabled_principal_cannot_initialize_registry_recover_or_claim()
    {
        await using var runtime = await Runtime(enabled: false);
        Assert.ThrowsAsync<UnauthorizedAccessException>(async () => await Drain(runtime));
        Assert.That(await db.RegistryState.CountAsync(), Is.Zero);
    }

    [Test]
    public async Task Concurrent_claims_are_disjoint_and_every_claim_has_one_durable_attempt()
    {
        await using var runtime = await Runtime();
        for (var i = 0; i < 15; i++) await Publish(Publication());
        var queue = Queue();
        var claims = await Task.WhenAll(Enumerable.Range(0, 3).Select(i => queue.Claim("worker-" + i, ["tests.fact-reader"], 5, default)));
        var leases = claims.SelectMany(c => c).ToArray();
        Assert.That(leases.Length, Is.EqualTo(15)); Assert.That(leases.Select(l => l.Id).Distinct().Count(), Is.EqualTo(15));
        Assert.That(await db.Attempts.CountAsync(a => a.Outcome == "processing"), Is.EqualTo(15));
    }

    [Test]
    public async Task Lost_or_expired_lease_cannot_renew_or_execute_and_recovery_preserves_attempt_history()
    {
        await using var runtime = await Runtime(); await Publish(Publication()); var queue = Queue();
        var stale = (await queue.Claim("dead-worker", ["tests.fact-reader"], 1, default)).Single(); await Expire();
        Assert.That(await queue.Renew(stale, default), Is.False);
        Assert.That(await queue.RecoverExpired(100, default), Is.EqualTo(1));
        var current = (await queue.Claim("new-worker", ["tests.fact-reader"], 1, default)).Single();
        Assert.That(current.Token, Is.Not.EqualTo(stale.Token)); Assert.That(current.AttemptNumber, Is.EqualTo(2));
        await using var scope = runtime.CreateAsyncScope(); var executor = scope.ServiceProvider.GetRequiredService<EventConsumerExecutor>();
        Assert.That(await executor.Execute(stale, default), Is.EqualTo(EventExecutionOutcome.LeaseLost));
        Assert.That(await executor.Execute(current, default), Is.EqualTo(EventExecutionOutcome.Completed));
        Assert.That(await db.Attempts.CountAsync(a => a.Outcome == "abandoned"), Is.EqualTo(1));
        Assert.That(await db.Attempts.CountAsync(a => a.Outcome == "completed"), Is.EqualTo(1));
        Assert.That(await Scalar("SELECT count(*) FROM public.consumer_effect"), Is.EqualTo(1));
    }

    [Test]
    public async Task Stale_completion_after_business_writes_rolls_back_instead_of_acknowledging_a_replacement_lease()
    {
        DeliveryLease? replacement = null;
        var behavior = new Behavior { AfterWrite = async (_, _, _) =>
        {
            await Expire(); var queue = Queue(); await queue.RecoverExpired(100, default);
            replacement = (await queue.Claim("replacement", ["tests.fact-reader"], 1, default)).Single();
        } };
        await using var runtime = await Runtime(behavior); await Publish(Publication());
        Assert.That((await Drain(runtime)).LeaseLost, Is.EqualTo(1));
        Assert.That(await Scalar("SELECT count(*) FROM public.consumer_effect"), Is.Zero);
        Assert.That(await db.Events.CountAsync(), Is.EqualTo(1));
        behavior.AfterWrite = (_, _, _) => Task.CompletedTask;
        await using var scope = runtime.CreateAsyncScope();
        Assert.That(await scope.ServiceProvider.GetRequiredService<EventConsumerExecutor>().Execute(replacement!, default), Is.EqualTo(EventExecutionOutcome.Completed));
        Assert.That(await Scalar("SELECT count(*) FROM public.consumer_effect"), Is.EqualTo(1));
    }

    [Test]
    public async Task Repeated_worker_deaths_exhaust_the_same_absolute_attempt_budget()
    {
        await using var runtime = await Runtime(maxAttempts: 1); await Publish(Publication()); var queue = Queue();
        await queue.Claim("dead-worker", ["tests.fact-reader"], 1, default); await Expire(); await queue.RecoverExpired(100, default);
        Assert.That((await db.Deliveries.AsNoTracking().SingleAsync()).Status, Is.EqualTo("dead-letter"));
        Assert.That(await queue.Claim("new-worker", ["tests.fact-reader"], 1, default), Is.Empty);
    }

    [Test]
    public async Task Heartbeat_keeps_a_long_transaction_owned_and_shutdown_rolls_back_inflight_effects()
    {
        var behavior = new Behavior { AfterWrite = async (_, _, ct) => await Task.Delay(TimeSpan.FromMilliseconds(1600), ct) };
        await using var runtime = await Runtime(behavior); await Publish(Publication());
        Assert.That((await Drain(runtime)).Completed, Is.EqualTo(1));
        await Publish(Publication()); behavior.AfterWrite = async (_, _, ct) => await Task.Delay(Timeout.InfiniteTimeSpan, ct);
        using var stopping = new CancellationTokenSource(TimeSpan.FromMilliseconds(150));
        var result = await Drain(runtime, ct: stopping.Token);
        Assert.That(result.Cancelled, Is.EqualTo(1)); Assert.That(result.StopReason, Is.EqualTo("cancelled"));
        Assert.That(await Scalar("SELECT count(*) FROM public.consumer_effect"), Is.EqualTo(1));
        Assert.That(await db.Events.CountAsync(), Is.EqualTo(3)); // two inputs, only the first output committed
        Assert.That(await db.Attempts.CountAsync(a => a.Outcome == "cancelled"), Is.EqualTo(1));
    }

    [Test]
    public async Task Continuous_host_uses_the_same_dispatcher_and_stops_cleanly()
    {
        await using var runtime = await Runtime(); await Publish(Publication());
        var health = new EventWorkerHealth();
        using var hosted = new EventWorkerHostedService(runtime.GetRequiredService<IServiceScopeFactory>(), runtime.GetRequiredService<EventWorkerOptions>(),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<EventWorkerHostedService>.Instance, health);
        Assert.That(health.Snapshot.State, Is.EqualTo(EventWorkerState.NotStarted));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await hosted.StartAsync(timeout.Token);
        while (!await db.Deliveries.AsNoTracking().AnyAsync(d => d.Status == "completed", timeout.Token)) await Task.Delay(20, timeout.Token);
        Assert.That(health.Snapshot.State, Is.EqualTo(EventWorkerState.Running));
        Assert.That(health.Snapshot.LastSuccessfulPoll, Is.Not.Null);
        await hosted.StopAsync(timeout.Token);
        Assert.That(health.Snapshot.State, Is.EqualTo(EventWorkerState.Stopped));
        Assert.That(await Scalar("SELECT count(*) FROM public.consumer_effect"), Is.EqualTo(1));
        Assert.That(await db.Attempts.CountAsync(a => a.Outcome == "completed"), Is.EqualTo(1));
    }

    [Test]
    public async Task Disabled_subscription_never_claims_and_finite_drain_does_not_wait_for_future_retries()
    {
        await using var runtime = await Runtime(); await Publish(Publication());
        await using (var pause = source.CreateCommand("UPDATE events.subscription SET enabled = false")) await pause.ExecuteNonQueryAsync();
        var result = await Drain(runtime); Assert.That(result.StopReason, Is.EqualTo("empty")); Assert.That(result.Claimed, Is.Zero);
        Assert.That(await db.Attempts.CountAsync(), Is.Zero);
    }
}
