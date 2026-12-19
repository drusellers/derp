using System.Text.Json;
using DERP.Abstractions;
using DERP.Abstractions.Events;
using DERP.Abstractions.Runtime;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace DERP.EventManagement;

public sealed record EventWorkerOptions
{
    public string ActorId { get; init; } = "events-worker";
    public string[] AllowedOperations { get; init; } = [];
    public int Concurrency { get; init; } = 4;
    public TimeSpan PollInterval { get; init; } = TimeSpan.FromSeconds(1);
    public TimeSpan HandlerTimeout { get; init; } = TimeSpan.FromMinutes(5);
    public TimeSpan RetryBaseDelay { get; init; } = TimeSpan.FromSeconds(2);
    public TimeSpan RetryMaxDelay { get; init; } = TimeSpan.FromMinutes(15);
    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(ActorId) || ActorId.Length > 200 || ActorId.Any(char.IsControl) || Concurrency is < 1 or > 32
            || PollInterval < TimeSpan.FromMilliseconds(10) || PollInterval > TimeSpan.FromMinutes(1)
            || HandlerTimeout < TimeSpan.FromSeconds(1) || HandlerTimeout > TimeSpan.FromMinutes(30)
            || RetryBaseDelay < TimeSpan.FromMilliseconds(10) || RetryMaxDelay < RetryBaseDelay || RetryMaxDelay > TimeSpan.FromDays(1)
            || AllowedOperations is null || AllowedOperations.Length > 32 || AllowedOperations.Any(p => string.IsNullOrWhiteSpace(p) || p.Length > 200 || p.Any(char.IsControl))) throw new ArgumentException("Invalid event worker settings.");
    }
}
/// <summary>Separate allowlisted service principal. Never inherits the initiating HTTP/CLI user's permissions.</summary>
public sealed class EventWorkerPrincipal : ICurrentActor, IOperationAuthorizer
{
    private readonly HashSet<string> grants;
    public string ActorId { get; }
    public EventWorkerPrincipal(EventWorkerOptions options) { options.Validate(); ActorId = options.ActorId; grants = options.AllowedOperations.ToHashSet(StringComparer.Ordinal); }
    public Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken cancellationToken = default) => Task.FromResult(grants.Contains(operation));
}
/// <summary>Scoped worker override for hosts that also serve human requests. Set before resolving handler services.</summary>
public sealed class EventExecutionIdentity { public EventWorkerPrincipal? Principal { get; internal set; } }
public sealed class EventPermanentFailureException(string message) : Exception(message);
public enum EventExecutionOutcome { Completed, Failed, LeaseLost, Cancelled }

public sealed class EventConsumerExecutor(NpgsqlDataSource source, EventRegistry registry, EventRegistryReconciler reconciler,
    EventDeliveryQueue queue, IServiceScopeFactory scopeFactory, EventWorkerPrincipal principal,
    EventWorkerOptions options, IEventScopeProvider scope, ILogger<EventConsumerExecutor> logger)
{
    public async Task<EventExecutionOutcome> Execute(DeliveryLease lease, CancellationToken stopping)
    {
        using var origin = OperationExecution.BeginOrigin(OperationInterface.Event, OperationExecution.Current.Host);
        await RequireWorker(stopping);
        using var execution = CancellationTokenSource.CreateLinkedTokenSource(stopping);
        execution.CancelAfter(options.HandlerTimeout);
        using var heartbeatStop = new CancellationTokenSource();
        var heartbeat = Heartbeat(lease, heartbeatStop.Token, execution);
        try
        {
            await using var connection = await source.OpenConnectionAsync(execution.Token);
            await using var transaction = await connection.BeginTransactionAsync(execution.Token);
            await reconciler.EnsureReady(transaction, execution.Token);
            var (metadata, data, subscription) = await Load(transaction, lease, execution.Token);
            var references = new List<EventEntityReference>();
            await using (var read = EventSql.Command(transaction, "SELECT entity_type, entity_id FROM events.entity_reference WHERE event_id = @id ORDER BY entity_type, entity_id"))
            {
                read.Add("id", lease.EventId); await using var reader = await read.ExecuteReaderAsync(execution.Token);
                while (await reader.ReadAsync(execution.Token)) references.Add(new(reader.GetString(0), reader.GetGuid(1)));
            }
            await using var services = scopeFactory.CreateAsyncScope();
            services.ServiceProvider.GetRequiredService<EventExecutionIdentity>().Principal = principal;
            var publisher = new PostgresEventPublisherFactory(registry, reconciler, principal, scope)
                .ForConsumer(subscription.ConsumerModule, principal, metadata.Scope, metadata.CorrelationId, metadata.Id);
            var context = new EventContext(transaction, metadata, references.AsReadOnly(), publisher, principal, principal, TimeProvider.System);
            // The contract requires transaction-only effects. Stop awaiting uncooperative handlers at the deadline;
            // disposing their transaction prevents subsequent durable writes through the provided context.
            var invocation = subscription.Invoke(services.ServiceProvider, context, data, execution.Token);
            _ = invocation.ContinueWith(t => _ = t.Exception, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            await invocation.WaitAsync(execution.Token);
            await queue.Complete(transaction, lease, execution.Token);
            await transaction.CommitAsync(execution.Token);
            return EventExecutionOutcome.Completed;
        }
        catch (EventLeaseLostException) { return EventExecutionOutcome.LeaseLost; }
        catch (Exception error)
        {
            var cancelled = error is OperationCanceledException;
            var permanent = error is EventPermanentFailureException or JsonException or UnauthorizedAccessException;
            var errorType = cancelled ? (stopping.IsCancellationRequested ? "worker-stopping" : "execution-cancelled") : error.GetType().Name;
            // Exception messages/SQL details may include business data; only bounded technical categories are retained/logged.
            errorType = errorType[..Math.Min(160, errorType.Length)];
            try
            {
                using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                var delay = TimeSpan.FromMilliseconds(Math.Min(options.RetryMaxDelay.TotalMilliseconds,
                    options.RetryBaseDelay.TotalMilliseconds * Math.Pow(2, Math.Min(lease.AttemptNumber - 1, 20)) * (0.8 + Random.Shared.NextDouble() * 0.4)));
                if (!await queue.Fail(lease, cancelled ? "cancelled" : "failed", errorType, permanent, delay, cleanup.Token)) return EventExecutionOutcome.LeaseLost;
            }
            catch (Exception persistence)
            {
                logger.LogWarning("Delivery {DeliveryId} for {EventType} failure persistence deferred to lease recovery ({ErrorType}).",
                    lease.Id, lease.EventType, persistence.GetType().Name);
            }
            logger.LogWarning("Delivery {DeliveryId} for {EventType} attempt {AttemptNumber} did not complete ({ErrorType}).",
                lease.Id, lease.EventType, lease.AttemptNumber, errorType);
            return cancelled ? EventExecutionOutcome.Cancelled : EventExecutionOutcome.Failed;
        }
        finally
        {
            heartbeatStop.Cancel();
            try { await heartbeat; } catch (OperationCanceledException) { }
        }
    }

    internal async Task RequireWorker(CancellationToken ct)
    {
        options.Validate();
        if (!scope.Scope.IsLocal || !await principal.IsAllowed("events.workers.run", Guid.Empty, ct))
            throw new UnauthorizedAccessException("The local event consumer service principal is not enabled.");
    }
    private async Task Heartbeat(DeliveryLease lease, CancellationToken stop, CancellationTokenSource execution)
    {
        try
        {
            while (true)
            {
                await Task.Delay(TimeSpan.FromSeconds(lease.LeaseSeconds / 3d), stop);
                if (!await queue.Renew(lease, stop)) { execution.Cancel(); return; }
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        catch (Exception) { execution.Cancel(); } // Uncertain ownership must never acknowledge or commit effects.
    }
    private async Task<(EventMetadata Metadata, JsonElement Data, EventSubscriptionDefinition Subscription)> Load(NpgsqlTransaction transaction, DeliveryLease lease, CancellationToken ct)
    {
        await using var read = EventSql.Command(transaction, """
            SELECT e.id, e.cloud_event_id, e.source, e.type, e.subject, e.occurred_at, e.published_at, e.correlation_id, e.causation_id, e.envelope, s.subscription_key
            FROM events.event e JOIN events.delivery d ON d.event_id = e.id JOIN events.subscription s ON s.id = d.subscription_id
            WHERE d.id = @id AND d.event_id = @event AND d.subscription_id = @subscription AND d.status = 'processing'
              AND d.lease_token = @token AND d.lease_owner = @worker AND d.attempt_count = @number AND d.lease_expires_at > clock_timestamp()
              AND e.scope_id = 'local' AND e.tenant_id IS NULL AND e.legal_entity_id IS NULL
            """);
        read.Add("id", lease.Id); read.Add("event", lease.EventId); read.Add("subscription", lease.SubscriptionId); read.Add("token", lease.Token);
        read.Add("worker", lease.WorkerId); read.Add("number", lease.AttemptNumber);
        await using var reader = await read.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct)) throw new EventLeaseLostException();
        var metadata = new EventMetadata(reader.GetGuid(0), reader.GetString(1), reader.GetString(2), reader.GetString(3), reader.IsDBNull(4) ? null : reader.GetString(4),
            reader.GetFieldValue<DateTimeOffset>(5), reader.GetFieldValue<DateTimeOffset>(6), reader.GetGuid(7), reader.IsDBNull(8) ? null : reader.GetGuid(8), EventScope.Local);
        var subscription = registry.Subscription(reader.GetString(10));
        if (subscription.EventType != metadata.Type) throw new EventPermanentFailureException("Subscription contract does not match the stored event.");
        using var document = JsonDocument.Parse(reader.GetString(9));
        return (metadata, document.RootElement.GetProperty("data").Clone(), subscription);
    }
}
