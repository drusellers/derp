using System.Data.Common;
using DERP.Abstractions;
using DERP.Abstractions.Events;
using DERP.Abstractions.Modules;
using Npgsql;
using NpgsqlTypes;

namespace DERP.EventManagement;

public sealed class LocalEventScopeProvider : IEventScopeProvider { public EventScope Scope => EventScope.Local; }

/// <summary>Creates publishers only for code-registered module types, never a caller-selected originating string.</summary>
public sealed class PostgresEventPublisherFactory(EventRegistry registry, EventRegistryReconciler reconciler,
    ICurrentActor actor, IEventScopeProvider scope) : IEventPublisherFactory
{
    public ITransactionalEventPublisher ForModule<TModule>() where TModule : IModule =>
        new Publisher(registry, reconciler, registry.ModuleFor(typeof(TModule)), actor, scope.Scope);

    internal ITransactionalEventPublisher ForConsumer(string module, ICurrentActor serviceActor, EventScope eventScope,
        Guid correlationId, Guid causationId) =>
        new Publisher(registry, reconciler, registry.Module(module).ModuleId, serviceActor, eventScope, correlationId, causationId);

    private sealed class Publisher(EventRegistry registry, EventRegistryReconciler reconciler, string owner,
        ICurrentActor actor, EventScope scope, Guid? defaultCorrelation = null, Guid? defaultCausation = null) : ITransactionalEventPublisher
    {
        public async Task<Guid> Publish<T>(DbTransaction transaction, string eventType, EventPublication<T> publication, CancellationToken ct = default)
        {
            var native = EventSql.Transaction(transaction);
            if (defaultCausation is { } parent && publication.CausationId is { } requested && requested != parent)
                throw new ArgumentException("A consumer cannot replace its actual causal parent.");
            publication = publication with { CorrelationId = publication.CorrelationId ?? defaultCorrelation,
                CausationId = publication.CausationId ?? defaultCausation };
            var envelope = CloudEvents.Create(registry.Get(eventType), owner, scope, actor.ActorId, publication);
            await reconciler.EnsureReady(native, ct);
            Guid? inserted;
            await using (var insert = EventSql.Command(native, """
                INSERT INTO events.event (id, cloud_event_id, source, type, subject, occurred_at, correlation_id, causation_id,
                  scope_id, tenant_id, legal_entity_id, envelope)
                VALUES (@id, @cloud, @source, @type, @subject, @occurred, @correlation, @causation, @scope, @tenant, @legal, @envelope)
                ON CONFLICT (id) DO NOTHING RETURNING id
                """))
            {
                insert.Add("id", envelope.Id); insert.Add("cloud", envelope.Id.ToString("D")); insert.Add("source", registry.Get(eventType).Source);
                insert.Add("type", eventType); insert.Add("subject", publication.Subject ?? Subject(envelope.Json), NpgsqlDbType.Text);
                insert.Add("occurred", envelope.OccurredAt); insert.Add("correlation", envelope.CorrelationId); insert.Add("causation", envelope.CausationId, NpgsqlDbType.Uuid);
                insert.Add("scope", scope.Id); insert.Add("tenant", scope.TenantId, NpgsqlDbType.Uuid); insert.Add("legal", scope.LegalEntityId, NpgsqlDbType.Uuid);
                insert.Add("envelope", envelope.Json, NpgsqlDbType.Jsonb);
                inserted = await insert.ExecuteScalarAsync(ct) as Guid?;
            }
            if (inserted is null)
            {
                await using var check = EventSql.Command(native, "SELECT envelope = @envelope FROM events.event WHERE id = @id AND scope_id = @scope AND tenant_id IS NULL AND legal_entity_id IS NULL");
                check.Add("envelope", envelope.Json, NpgsqlDbType.Jsonb); check.Add("id", envelope.Id); check.Add("scope", scope.Id);
                if (await check.ExecuteScalarAsync(ct) is not true) throw new InvalidOperationException("Publication identity belongs to a different immutable fact.");
                var references = new HashSet<EventEntityReference>();
                await using var read = EventSql.Command(native, "SELECT entity_type, entity_id FROM events.entity_reference WHERE event_id = @id");
                read.Add("id", envelope.Id);
                await using (var reader = await read.ExecuteReaderAsync(ct))
                    while (await reader.ReadAsync(ct)) references.Add(new(reader.GetString(0), reader.GetGuid(1)));
                if (!references.SetEquals(envelope.Entities)) throw new InvalidOperationException("Publication identity belongs to different entity references.");
                // No implicit historical fan-out when a new subscription is introduced later.
                return envelope.Id;
            }
            if (envelope.Entities.Count > 0)
            {
                await using var references = EventSql.Command(native, """
                    INSERT INTO events.entity_reference (event_id, entity_type, entity_id)
                    SELECT @id, reference.type, reference.id FROM unnest(@types::text[], @ids::uuid[]) AS reference(type, id)
                    """);
                references.Add("id", envelope.Id);
                references.Add("types", envelope.Entities.Select(e => e.EntityType).ToArray(), NpgsqlDbType.Array | NpgsqlDbType.Text);
                references.Add("ids", envelope.Entities.Select(e => e.EntityId).ToArray(), NpgsqlDbType.Array | NpgsqlDbType.Uuid);
                await references.ExecuteNonQueryAsync(ct);
            }
            var subscriptions = registry.Subscriptions.Where(s => s.EventType == eventType).Select(s => s.Key).ToArray();
            if (subscriptions.Length > 0)
            {
                await using var fanout = EventSql.Command(native, """
                    INSERT INTO events.delivery (event_id, subscription_id, attempt_limit, attempt_count)
                    SELECT @id, id, max_attempts, 0 FROM events.subscription
                    WHERE registered AND event_type = @type AND subscription_key = ANY(@keys)
                    """);
                fanout.Add("id", envelope.Id); fanout.Add("type", eventType); fanout.Add("keys", subscriptions, NpgsqlDbType.Array | NpgsqlDbType.Text);
                if (await fanout.ExecuteNonQueryAsync(ct) != subscriptions.Length)
                    throw new InvalidOperationException("Subscriber identities are not synchronized; publication must roll back.");
            }
            return envelope.Id;
        }
        private static string? Subject(string json)
        {
            using var document = System.Text.Json.JsonDocument.Parse(json);
            return document.RootElement.TryGetProperty("subject", out var value) ? value.GetString() : null;
        }
    }
}
