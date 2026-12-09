using DERP.Abstractions.Events;
using DERP.Stock;
using Npgsql;

namespace DERP.Planning;

/// <summary>One transaction, deduplicated per subscription/event/scope. No proposal refresh, buying or accounting.</summary>
public sealed class PlanningStockChangeHandler : IEventHandler<StockMovementFact>
{
    public async Task Handle(EventContext context, StockMovementFact fact, CancellationToken ct)
    {
        if (!context.Event.Scope.IsLocal || context.Transaction is not NpgsqlTransaction transaction || transaction.Connection is null)
            throw new UnauthorizedAccessException("Local active PostgreSQL event context is required.");
        _ = transaction.IsolationLevel;
        var subscription = PlanningStockEvents.Subscription(context.Event.Type);
        if (fact.ItemId == Guid.Empty || fact.MovementId == Guid.Empty) throw new ArgumentException("Invalid Stock fact identity.");
        var warehouses = new[] { fact.SourceWarehouseId, fact.DestinationWarehouseId }.OfType<Guid>().Distinct().Order().ToArray();
        if (warehouses.Length == 0 || warehouses.Contains(Guid.Empty)) throw new ArgumentException("Stock fact requires affected warehouses.");
        foreach (var resource in warehouses.Append(fact.ItemId))
            if (!await context.Authorizer.IsAllowed("RecordProposalStockChange", resource, ct)) throw new UnauthorizedAccessException("Planning consumer service grant denied.");
        var scopes = new List<(Guid Id, Guid Warehouse)>();
        await using (var read = new NpgsqlCommand("""
            SELECT id, warehouse_id FROM planning.proposal_scopes WHERE item_id = @item AND warehouse_id = ANY(@warehouses)
            ORDER BY warehouse_id FOR UPDATE
            """, transaction.Connection, transaction))
        {
            read.Parameters.AddWithValue("item", fact.ItemId); read.Parameters.AddWithValue("warehouses", warehouses);
            await using var reader = await read.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct)) scopes.Add((reader.GetGuid(0), reader.GetGuid(1)));
        }
        foreach (var scope in scopes)
        {
            var noticeId = Guid.NewGuid(); Guid? observedBy;
            await using (var insert = new NpgsqlCommand("""
                INSERT INTO planning.stock_change_notices (id, scope_id, event_id, subscription_key, movement_id, event_type, item_id, warehouse_id,
                  occurred_at, recorded_at, recorded_by, observed_by_refresh_id, observed_at)
                SELECT @notice, s.id, e.id, @subscription, @movement, e.type, s.item_id, s.warehouse_id, e.occurred_at, clock_timestamp(), @actor,
                  CASE WHEN s.last_observed_snapshot IS NOT NULL AND pg_visible_in_snapshot(e.published_transaction, s.last_observed_snapshot::pg_snapshot) THEN s.last_refresh_id END,
                  CASE WHEN s.last_observed_snapshot IS NOT NULL AND pg_visible_in_snapshot(e.published_transaction, s.last_observed_snapshot::pg_snapshot) THEN clock_timestamp() END
                FROM planning.proposal_scopes s JOIN events.event e ON e.id = @event
                WHERE s.id = @scope AND e.scope_id = 'local' AND e.tenant_id IS NULL AND e.legal_entity_id IS NULL
                ON CONFLICT (scope_id, event_id, subscription_key) DO NOTHING RETURNING observed_by_refresh_id
                """, transaction.Connection, transaction))
            {
                insert.Parameters.AddWithValue("notice", noticeId); insert.Parameters.AddWithValue("subscription", subscription); insert.Parameters.AddWithValue("movement", fact.MovementId);
                insert.Parameters.AddWithValue("actor", context.Actor.ActorId); insert.Parameters.AddWithValue("event", context.Event.Id); insert.Parameters.AddWithValue("scope", scope.Id);
                await using var reader = await insert.ExecuteReaderAsync(ct);
                if (!await reader.ReadAsync(ct)) continue;
                observedBy = reader.IsDBNull(0) ? null : reader.GetGuid(0);
            }
            // Concurrent SERIALIZABLE refresh/conversion must retry with a fresh snapshot, even if this delivery was late.
            await using (var touch = new NpgsqlCommand("UPDATE planning.proposal_scopes SET version = gen_random_uuid(), modified_at = clock_timestamp(), modified_by = @actor WHERE id = @id", transaction.Connection, transaction))
            { touch.Parameters.AddWithValue("actor", context.Actor.ActorId); touch.Parameters.AddWithValue("id", scope.Id); await touch.ExecuteNonQueryAsync(ct); }
            await context.Publisher.Publish<ProposalStockChangeRecorded>(transaction, PlanningStockEvents.Recorded,
                new(noticeId, new(noticeId, context.Event.Id, fact.MovementId, fact.ItemId, scope.Warehouse, observedBy), context.Clock.GetUtcNow(),
                    Entities: [new("ims.planning.stock-notice", noticeId), new("ims.inventory.item", fact.ItemId), new("wms.warehouse", scope.Warehouse), new("wms.stock.movement", fact.MovementId)]), ct);
        }
    }
}
