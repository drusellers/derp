using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DERP.Abstractions;
using DERP.Abstractions.Events;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;

namespace DERP.EventManagement;

public sealed record EventControlCommand(Guid CommandId, Guid TargetId, Guid ExpectedRevision, string Reason);
public sealed record EventControlResult(Guid TargetId, string Operation, Guid Revision, bool? Enabled = null, string? Status = null, int? AttemptLimit = null);

/// <summary>Audited/idempotent technical controls. No event fabrication, payload editing, pruning or retry-budget reset.</summary>
public sealed class EventOperations(NpgsqlDataSource source, EventQueries queries, EventRegistryReconciler reconciler, ICurrentActor actor)
{
    public Task<EventControlResult> Enable(EventControlCommand command, CancellationToken ct = default) => Execute("enable", command, ct);
    public Task<EventControlResult> Disable(EventControlCommand command, CancellationToken ct = default) => Execute("disable", command, ct);
    public Task<EventControlResult> Redrive(EventControlCommand command, CancellationToken ct = default) => Execute("redrive", command, ct);
    private async Task<EventControlResult> Execute(string operation, EventControlCommand command, CancellationToken ct)
    {
        await queries.Require(operation == "redrive" ? "events.deliveries.redrive" : "events.subscriptions.manage", ct);
        EventQueries.Id(command.CommandId); EventQueries.Id(command.TargetId); EventQueries.Id(command.ExpectedRevision);
        if (string.IsNullOrWhiteSpace(command.Reason) || command.Reason.Length > 1000 || command.Reason.Any(char.IsControl)
            || string.IsNullOrWhiteSpace(actor.ActorId) || actor.ActorId.Length > 200 || actor.ActorId.Any(char.IsControl)) throw new ArgumentException("A bounded audit actor and reason are required.");
        command = command with { Reason = command.Reason.Trim() };
        if (operation == "redrive" && !await (await queries.ReadableDeliveries(ct)).AnyAsync(d => d.Id == command.TargetId, ct)) throw new KeyNotFoundException("Delivery was not found.");
        var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { operation, command, Actor = actor.ActorId, Scope = "local" }, EventJson.Options))));
        await using var connection = await source.OpenConnectionAsync(ct); await using var transaction = await connection.BeginTransactionAsync(ct);
        await reconciler.EnsureReady(transaction, ct);
        await using (var commandLock = EventSql.Command(transaction, "SELECT pg_advisory_xact_lock(hashtextextended(@command::text, 917))"))
        { commandLock.Add("command", command.CommandId); await commandLock.ExecuteNonQueryAsync(ct); }
        await using (var prior = EventSql.Command(transaction, "SELECT request_hash, result_json FROM events.operation WHERE id = @command AND scope_id = 'local'"))
        {
            prior.Add("command", command.CommandId); await using var reader = await prior.ExecuteReaderAsync(ct);
            if (await reader.ReadAsync(ct))
            {
                if (reader.GetString(0) != hash) throw new InvalidOperationException("Command identity belongs to a different retained request.");
                return JsonSerializer.Deserialize<EventControlResult>(reader.GetString(1), EventJson.Options)!;
            }
        }
        var result = operation == "redrive" ? await Redrive(transaction, command, ct) : await SetEnabled(transaction, operation, command, ct);
        await using (var receipt = EventSql.Command(transaction, """
            INSERT INTO events.operation (id, scope_id, operation, actor, reason, request_hash, result_json)
            VALUES (@command, 'local', @operation, @actor, @reason, @hash, @result)
            """))
        {
            receipt.Add("command", command.CommandId); receipt.Add("operation", operation); receipt.Add("actor", actor.ActorId); receipt.Add("reason", command.Reason);
            receipt.Add("hash", hash); receipt.Add("result", JsonSerializer.Serialize(result, EventJson.Options), NpgsqlDbType.Jsonb); await receipt.ExecuteNonQueryAsync(ct);
        }
        await transaction.CommitAsync(ct); return result;
    }
    private static async Task<EventControlResult> SetEnabled(NpgsqlTransaction transaction, string operation, EventControlCommand command, CancellationToken ct)
    {
        Guid revision;
        await using (var current = EventSql.Command(transaction, "SELECT revision FROM events.subscription WHERE id = @target FOR UPDATE"))
        {
            current.Add("target", command.TargetId); revision = (await current.ExecuteScalarAsync(ct)) as Guid? ?? throw new KeyNotFoundException("Subscription was not found.");
        }
        if (revision != command.ExpectedRevision) throw new DbUpdateConcurrencyException("Subscription changed; reload before retrying.");
        await using var update = EventSql.Command(transaction, "UPDATE events.subscription SET enabled = @enabled, revision = gen_random_uuid(), updated_at = clock_timestamp() WHERE id = @target RETURNING revision");
        update.Add("enabled", operation == "enable"); update.Add("target", command.TargetId);
        return new(command.TargetId, operation, (Guid)(await update.ExecuteScalarAsync(ct))!, operation == "enable");
    }
    private static async Task<EventControlResult> Redrive(NpgsqlTransaction transaction, EventControlCommand command, CancellationToken ct)
    {
        Guid revision; string status;
        await using (var current = EventSql.Command(transaction, """
            SELECT d.revision, d.status FROM events.delivery d JOIN events.event e ON e.id = d.event_id
            WHERE d.id = @target AND e.scope_id = 'local' AND e.tenant_id IS NULL AND e.legal_entity_id IS NULL FOR UPDATE OF d
            """))
        {
            current.Add("target", command.TargetId); await using var reader = await current.ExecuteReaderAsync(ct);
            if (!await reader.ReadAsync(ct)) throw new KeyNotFoundException("Delivery was not found.");
            revision = reader.GetGuid(0); status = reader.GetString(1);
        }
        if (revision != command.ExpectedRevision) throw new DbUpdateConcurrencyException("Delivery changed; reload before retrying.");
        if (status != "dead-letter") throw new InvalidOperationException("Only a dead-letter delivery can be redriven.");
        await using var update = EventSql.Command(transaction, """
            UPDATE events.delivery d SET status = 'retrying', available_at = clock_timestamp(), attempt_limit = attempt_count + s.max_attempts,
              lease_owner = NULL, lease_token = NULL, lease_expires_at = NULL, last_error = NULL, revision = gen_random_uuid()
            FROM events.subscription s WHERE d.id = @target AND s.id = d.subscription_id RETURNING d.revision, d.attempt_limit
            """);
        update.Add("target", command.TargetId); await using var result = await update.ExecuteReaderAsync(ct); await result.ReadAsync(ct);
        return new(command.TargetId, "redrive", result.GetGuid(0), Status: "retrying", AttemptLimit: result.GetInt32(1));
    }
}
