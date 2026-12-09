using Npgsql;

namespace DERP.EventManagement;

/// <summary>Short code-registry bootstrap. Never enables paused subscriptions, reuses identities or downgrades a manifest.</summary>
public sealed class EventRegistryReconciler(EventRegistry registry)
{
    private const long RegistryLock = 0x4445525045565431;
    private static readonly Guid SubscriptionNamespace = new("bfa2a47a-1c79-51bc-b772-fab10fcd2720");
    public static Guid SubscriptionId(string key) => CloudEvents.Identity(SubscriptionNamespace, "/derp/subscriptions", key);

    public async Task Reconcile(NpgsqlDataSource source, CancellationToken ct = default)
    {
        await using var connection = await source.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await ReconcileLocked(transaction, allowUpgrade: true, ct);
        await transaction.CommitAsync(ct);
    }

    internal async Task EnsureReady(NpgsqlTransaction transaction, CancellationToken ct)
    {
        var state = await State(transaction, false, ct);
        if (state is null) { await ReconcileLocked(transaction, allowUpgrade: false, ct); return; }
        await Lock(transaction, shared: true, ct);
        // Row locking detects a stale SERIALIZABLE/REPEATABLE READ snapshot instead of accepting an old generation.
        state = await State(transaction, true, ct);
        if (state is null || state.Version != EventRegistry.ManifestVersion || state.Hash != registry.Fingerprint)
            throw new InvalidOperationException("The event registry generation is incompatible with this host. Deploy matching code and reconcile before publishing or claiming.");
    }

    private async Task ReconcileLocked(NpgsqlTransaction transaction, bool allowUpgrade, CancellationToken ct)
    {
        await Lock(transaction, shared: false, ct);
        var state = await State(transaction, true, ct);
        if (state is not null)
        {
            if (state.Version == EventRegistry.ManifestVersion && state.Hash == registry.Fingerprint) return;
            if (!allowUpgrade || state.Version >= EventRegistry.ManifestVersion)
                throw new InvalidOperationException("Incompatible event registry; bump the code manifest for a deliberate compatible deployment. Old hosts cannot replace it.");
            await using var active = EventSql.Command(transaction,
                "SELECT EXISTS (SELECT 1 FROM events.delivery WHERE status = 'processing' AND lease_expires_at > clock_timestamp())");
            if ((bool)(await active.ExecuteScalarAsync(ct))!) throw new InvalidOperationException("Wait for active event leases before upgrading the registry manifest.");
        }
        var existing = new Dictionary<string, (string Type, string Module)>(StringComparer.Ordinal);
        await using (var read = EventSql.Command(transaction, "SELECT subscription_key, event_type, consumer_module FROM events.subscription"))
        await using (var reader = await read.ExecuteReaderAsync(ct))
            while (await reader.ReadAsync(ct)) existing.Add(reader.GetString(0), (reader.GetString(1), reader.GetString(2)));
        foreach (var subscription in registry.Subscriptions)
            if (existing.TryGetValue(subscription.Key, out var previous) && (previous.Type != subscription.EventType || previous.Module != subscription.ConsumerModule))
                throw new InvalidOperationException("A subscription key cannot be reassigned to another contract or consumer.");
        await using (var retire = EventSql.Command(transaction, "UPDATE events.subscription SET registered = false, revision = gen_random_uuid(), updated_at = clock_timestamp() WHERE registered"))
            await retire.ExecuteNonQueryAsync(ct);
        foreach (var subscription in registry.Subscriptions)
        {
            await using var upsert = EventSql.Command(transaction, """
                INSERT INTO events.subscription (id, subscription_key, event_type, consumer_module, registered, enabled, max_attempts, lease_seconds)
                VALUES (@id, @key, @type, @module, true, true, @attempts, @lease)
                ON CONFLICT (subscription_key) DO UPDATE SET registered = true,
                  max_attempts = EXCLUDED.max_attempts, lease_seconds = EXCLUDED.lease_seconds,
                  revision = gen_random_uuid(), updated_at = clock_timestamp()
                """);
            upsert.Add("id", SubscriptionId(subscription.Key)); upsert.Add("key", subscription.Key); upsert.Add("type", subscription.EventType);
            upsert.Add("module", subscription.ConsumerModule); upsert.Add("attempts", subscription.MaxAttempts);
            upsert.Add("lease", checked((int)subscription.LeaseDuration.TotalSeconds));
            await upsert.ExecuteNonQueryAsync(ct);
        }
        await using var write = EventSql.Command(transaction, """
            INSERT INTO events.registry_state (id, manifest_version, fingerprint) VALUES (1, @version, @hash)
            ON CONFLICT (id) DO UPDATE SET manifest_version = EXCLUDED.manifest_version,
              fingerprint = EXCLUDED.fingerprint, updated_at = clock_timestamp()
            """);
        write.Add("version", EventRegistry.ManifestVersion); write.Add("hash", registry.Fingerprint);
        await write.ExecuteNonQueryAsync(ct);
    }
    private static async Task Lock(NpgsqlTransaction transaction, bool shared, CancellationToken ct)
    {
        await using var command = EventSql.Command(transaction, shared ? "SELECT pg_advisory_xact_lock_shared(@key)" : "SELECT pg_advisory_xact_lock(@key)");
        command.Add("key", RegistryLock); await command.ExecuteNonQueryAsync(ct);
    }
    private static async Task<RegistryState?> State(NpgsqlTransaction transaction, bool locked, CancellationToken ct)
    {
        await using var command = EventSql.Command(transaction, "SELECT manifest_version, fingerprint FROM events.registry_state WHERE id = 1" + (locked ? " FOR SHARE" : ""));
        await using var reader = await command.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct) ? new(reader.GetInt32(0), reader.GetString(1)) : null;
    }
    private sealed record RegistryState(int Version, string Hash);
}
