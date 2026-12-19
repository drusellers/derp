using Npgsql;
using NpgsqlTypes;

namespace DERP.EventManagement;

public sealed record DeliveryLease(Guid Id, Guid EventId, Guid SubscriptionId, int AttemptNumber, Guid Token,
    DateTimeOffset ExpiresAt, int LeaseSeconds, string WorkerId, string EventType);
public sealed class EventLeaseLostException() : InvalidOperationException("Event lease is no longer owned by this execution.");

/// <summary>Native PostgreSQL queue. Claims/attempts and fenced transitions are always atomic.</summary>
public sealed class EventDeliveryQueue(NpgsqlDataSource source, EventRegistryReconciler reconciler)
{
    public async Task<IReadOnlyList<DeliveryLease>> Claim(string workerId, string[] supportedSubscriptions, int batchSize, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(workerId) || workerId.Length > 200 || batchSize is < 1 or > 100) throw new ArgumentException("Invalid worker claim parameters.");
        if (supportedSubscriptions.Length == 0) return [];
        await using var connection = await source.OpenConnectionAsync(ct); await using var transaction = await connection.BeginTransactionAsync(ct);
        await reconciler.EnsureReady(transaction, ct);
        var rows = new List<DeliveryLease>();
        await using (var claim = EventSql.Command(transaction, """
            WITH candidates AS (
              SELECT d.id, s.lease_seconds, e.type AS event_type FROM events.delivery d
              JOIN events.subscription s ON s.id = d.subscription_id JOIN events.event e ON e.id = d.event_id
              WHERE d.status IN ('pending','retrying') AND d.available_at <= clock_timestamp() AND d.attempt_count < d.attempt_limit
                AND s.enabled AND s.registered AND s.subscription_key = ANY(@keys)
                AND e.scope_id = 'local' AND e.tenant_id IS NULL AND e.legal_entity_id IS NULL
              ORDER BY d.available_at, d.id FOR UPDATE OF d SKIP LOCKED FOR SHARE OF s SKIP LOCKED LIMIT @batch
            )
            UPDATE events.delivery d SET status = 'processing', lease_owner = @worker,
              lease_token = gen_random_uuid(), lease_expires_at = clock_timestamp() + c.lease_seconds * interval '1 second',
              attempt_count = d.attempt_count + 1, revision = gen_random_uuid()
            FROM candidates c WHERE d.id = c.id
            RETURNING d.id, d.event_id, d.subscription_id, d.attempt_count, d.lease_token, d.lease_expires_at, c.lease_seconds, c.event_type
            """))
        {
            claim.Add("keys", supportedSubscriptions, NpgsqlDbType.Array | NpgsqlDbType.Text); claim.Add("batch", batchSize); claim.Add("worker", workerId);
            await using var reader = await claim.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct)) rows.Add(new(reader.GetGuid(0), reader.GetGuid(1), reader.GetGuid(2), reader.GetInt32(3),
                reader.GetGuid(4), reader.GetFieldValue<DateTimeOffset>(5), reader.GetInt32(6), workerId, reader.GetString(7)));
        }
        if (rows.Count > 0)
        {
            await using var attempts = EventSql.Command(transaction, """
                INSERT INTO events.delivery_attempt (delivery_id, attempt_number, worker_id, lease_token)
                SELECT r.id, r.number, @worker, r.token FROM unnest(@ids::uuid[], @numbers::int[], @tokens::uuid[]) r(id, number, token)
                """);
            attempts.Add("ids", rows.Select(r => r.Id).ToArray(), NpgsqlDbType.Array | NpgsqlDbType.Uuid);
            attempts.Add("numbers", rows.Select(r => r.AttemptNumber).ToArray(), NpgsqlDbType.Array | NpgsqlDbType.Integer);
            attempts.Add("tokens", rows.Select(r => r.Token).ToArray(), NpgsqlDbType.Array | NpgsqlDbType.Uuid); attempts.Add("worker", workerId);
            if (await attempts.ExecuteNonQueryAsync(ct) != rows.Count) throw new InvalidOperationException("Claim history did not persist atomically.");
        }
        await transaction.CommitAsync(ct); return rows.AsReadOnly();
    }

    public async Task<bool> Renew(DeliveryLease lease, CancellationToken ct)
    {
        await using var command = source.CreateCommand("""
            UPDATE events.delivery d SET lease_expires_at = clock_timestamp() + @seconds * interval '1 second', revision = gen_random_uuid()
            WHERE d.id = @id AND d.status = 'processing' AND d.lease_token = @token AND d.lease_owner = @worker
              AND d.lease_expires_at > clock_timestamp()
              AND EXISTS (SELECT 1 FROM events.event e WHERE e.id = d.event_id AND e.scope_id = 'local' AND e.tenant_id IS NULL AND e.legal_entity_id IS NULL)
            """);
        LeaseParameters(command, lease); command.Add("seconds", lease.LeaseSeconds);
        return await command.ExecuteNonQueryAsync(ct) == 1;
    }

    internal async Task Complete(NpgsqlTransaction transaction, DeliveryLease lease, CancellationToken ct)
    {
        await reconciler.EnsureReady(transaction, ct);
        await using var complete = EventSql.Command(transaction, """
            UPDATE events.delivery d SET status = 'completed', completed_at = clock_timestamp(),
              lease_owner = NULL, lease_token = NULL, lease_expires_at = NULL, last_error = NULL, revision = gen_random_uuid()
            WHERE d.id = @id AND d.status = 'processing' AND d.lease_token = @token AND d.lease_owner = @worker
              AND d.attempt_count = @number AND d.lease_expires_at > clock_timestamp()
              AND EXISTS (SELECT 1 FROM events.event e WHERE e.id = d.event_id AND e.scope_id = 'local' AND e.tenant_id IS NULL AND e.legal_entity_id IS NULL)
            """);
        LeaseParameters(complete, lease); complete.Add("number", lease.AttemptNumber);
        if (await complete.ExecuteNonQueryAsync(ct) != 1) throw new EventLeaseLostException();
        await CloseAttempt(transaction, lease, "completed", null, null, ct);
    }

    internal async Task<bool> Fail(DeliveryLease lease, string outcome, string errorType, bool permanent, TimeSpan delay, CancellationToken ct)
    {
        if (outcome is not ("failed" or "cancelled")) throw new ArgumentException("Invalid failure outcome.");
        await using var connection = await source.OpenConnectionAsync(ct); await using var transaction = await connection.BeginTransactionAsync(ct);
        await reconciler.EnsureReady(transaction, ct);
        await using var failure = EventSql.Command(transaction, """
            UPDATE events.delivery d SET status = CASE WHEN @permanent OR attempt_count >= attempt_limit THEN 'dead-letter' ELSE 'retrying' END,
              available_at = clock_timestamp() + @delay, lease_owner = NULL, lease_token = NULL, lease_expires_at = NULL,
              last_error = @error, revision = gen_random_uuid()
            WHERE d.id = @id AND d.status = 'processing' AND d.lease_token = @token AND d.lease_owner = @worker
              AND d.attempt_count = @number AND d.lease_expires_at > clock_timestamp()
              AND EXISTS (SELECT 1 FROM events.event e WHERE e.id = d.event_id AND e.scope_id = 'local' AND e.tenant_id IS NULL AND e.legal_entity_id IS NULL)
            """);
        LeaseParameters(failure, lease); failure.Add("number", lease.AttemptNumber); failure.Add("permanent", permanent);
        failure.Add("delay", delay, NpgsqlDbType.Interval); failure.Add("error", errorType);
        if (await failure.ExecuteNonQueryAsync(ct) != 1) { await transaction.RollbackAsync(ct); return false; }
        await CloseAttempt(transaction, lease, outcome, errorType, "Consumer execution did not complete; business effects were rolled back.", ct);
        await transaction.CommitAsync(ct); return true;
    }

    public async Task<int> RecoverExpired(int limit, CancellationToken ct)
    {
        if (limit is < 1 or > 1000) throw new ArgumentException("Invalid recovery batch size.");
        await using var connection = await source.OpenConnectionAsync(ct); await using var transaction = await connection.BeginTransactionAsync(ct);
        await reconciler.EnsureReady(transaction, ct);
        await using var recover = EventSql.Command(transaction, """
            WITH expired AS (
              SELECT d.id, d.attempt_count, d.attempt_limit, d.lease_token FROM events.delivery d JOIN events.event e ON e.id = d.event_id
              WHERE d.status = 'processing' AND d.lease_expires_at <= clock_timestamp()
                AND e.scope_id = 'local' AND e.tenant_id IS NULL AND e.legal_entity_id IS NULL
              ORDER BY d.lease_expires_at, d.id FOR UPDATE OF d SKIP LOCKED LIMIT @limit
            ), closed AS (
              UPDATE events.delivery_attempt a SET outcome = 'abandoned', completed_at = clock_timestamp(),
                error_type = 'lease-expired', error_message = 'Worker lease expired before a committed result.'
              FROM expired x WHERE a.delivery_id = x.id AND a.attempt_number = x.attempt_count AND a.lease_token = x.lease_token AND a.outcome = 'processing'
              RETURNING a.delivery_id
            ), recovered AS (
              UPDATE events.delivery d SET status = CASE WHEN x.attempt_count >= x.attempt_limit THEN 'dead-letter' ELSE 'retrying' END,
                available_at = clock_timestamp(), lease_owner = NULL, lease_token = NULL, lease_expires_at = NULL,
                last_error = 'lease-expired', revision = gen_random_uuid()
              FROM expired x JOIN closed c ON c.delivery_id = x.id WHERE d.id = x.id RETURNING d.id
            ) SELECT count(*) FROM recovered
            """);
        recover.Add("limit", limit); var count = checked((int)(long)(await recover.ExecuteScalarAsync(ct))!);
        await transaction.CommitAsync(ct); return count;
    }

    internal async Task<long> RemainingDue(string[] supportedSubscriptions, CancellationToken ct)
    {
        if (supportedSubscriptions.Length == 0) return 0;
        await using var count = source.CreateCommand("""
            SELECT count(*) FROM events.delivery d JOIN events.subscription s ON s.id = d.subscription_id JOIN events.event e ON e.id = d.event_id
            WHERE d.status IN ('pending','retrying') AND d.available_at <= clock_timestamp() AND d.attempt_count < d.attempt_limit
              AND s.enabled AND s.registered AND s.subscription_key = ANY(@keys)
              AND e.scope_id = 'local' AND e.tenant_id IS NULL AND e.legal_entity_id IS NULL
            """);
        count.Add("keys", supportedSubscriptions, NpgsqlDbType.Array | NpgsqlDbType.Text);
        return (long)(await count.ExecuteScalarAsync(ct))!;
    }

    private static async Task CloseAttempt(NpgsqlTransaction transaction, DeliveryLease lease, string outcome, string? errorType, string? errorMessage, CancellationToken ct)
    {
        await using var attempt = EventSql.Command(transaction, """
            UPDATE events.delivery_attempt SET outcome = @outcome, completed_at = clock_timestamp(), error_type = @error, error_message = @message
            WHERE delivery_id = @id AND attempt_number = @number AND lease_token = @token AND worker_id = @worker AND outcome = 'processing'
            """);
        LeaseParameters(attempt, lease); attempt.Add("number", lease.AttemptNumber); attempt.Add("outcome", outcome);
        attempt.Add("error", errorType, NpgsqlDbType.Text); attempt.Add("message", errorMessage, NpgsqlDbType.Text);
        if (await attempt.ExecuteNonQueryAsync(ct) != 1) throw new EventLeaseLostException();
    }
    private static void LeaseParameters(NpgsqlCommand command, DeliveryLease lease)
    {
        command.Add("id", lease.Id); command.Add("token", lease.Token); command.Add("worker", lease.WorkerId);
    }
}
