using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DERP.Abstractions.Events;

namespace DERP.EventManagement;

public sealed record CloudEventEnvelope(Guid Id, string Json, IReadOnlyList<EventEntityReference> Entities,
    Guid CorrelationId, Guid? CausationId, DateTimeOffset OccurredAt);

/// <summary>Platform-owned structured CloudEvents 1.0; payload and business meaning remain module-owned.</summary>
public static class CloudEvents
{
    public const int MaximumEnvelopeBytes = 262144;
    public static Guid Identity(Guid factId, string source, string type)
    {
        if (factId == Guid.Empty) throw new ArgumentException("An event publication requires a stable business fact UUID.");
        var name = Encoding.UTF8.GetBytes(source + "|" + type);
        var input = new byte[16 + name.Length];
        factId.TryWriteBytes(input.AsSpan(0, 16), bigEndian: true, out _);
        name.CopyTo(input, 16);
        var hash = SHA1.HashData(input); // RFC 9562 UUIDv5 identity, not a security primitive.
        hash[6] = (byte)((hash[6] & 15) | 0x50); hash[8] = (byte)((hash[8] & 63) | 0x80);
        return new Guid(hash.AsSpan(0, 16), bigEndian: true);
    }

    public static CloudEventEnvelope Create<T>(EventContract contract, string publisherModule, EventScope scope,
        string actor, EventPublication<T> publication)
    {
        ArgumentNullException.ThrowIfNull(publication);
        if (!scope.IsLocal) throw new UnauthorizedAccessException("This host does not support the requested event scope.");
        if (contract.OwnerModule != publisherModule || contract.PayloadType != typeof(T)) throw new UnauthorizedAccessException("Module is not an originating publisher for this contract.");
        if (contract.Status == EventContractStatus.Retired || contract.Classification == EventClassification.Domain)
            throw new InvalidOperationException("This event contract is not available for durable publication.");
        if (string.IsNullOrWhiteSpace(actor) || actor.Length > 200 || publication.Data is null
            || publication.OccurredAt == default || publication.CorrelationId == Guid.Empty || publication.CausationId == Guid.Empty)
            throw new ArgumentException("Publication requires a valid actor, payload, occurrence time and correlation context.");
        if (publication.Data.GetType() != typeof(T)) throw new ArgumentException("Event payload must use its exact registered DTO type.");
        var id = Identity(publication.FactId, contract.Source, contract.Type);
        if (publication.CausationId == id) throw new ArgumentException("An event cannot cause itself.");
        var entities = (publication.Entities ?? []).Distinct().OrderBy(e => e.EntityType, StringComparer.Ordinal).ThenBy(e => e.EntityId).ToArray();
        if (entities.Length > 128 || entities.Any(e => e.EntityId == Guid.Empty || !contract.EntityTypes.Contains(e.EntityType, StringComparer.Ordinal)))
            throw new ArgumentException("Event entity references must use the contract's declared types and stable UUIDs.");
        foreach (var entity in entities) EventRegistry.ValidateEntityType(entity.EntityType);
        if (contract.SubjectType is { } subjectType && !entities.Any(e => e.EntityType == subjectType))
            throw new ArgumentException("The event's declared subject must have a structured entity reference.");
        var subject = publication.Subject;
        if (subject is null && contract.SubjectType is { } subjectKind)
            subject = subjectKind + "/" + entities.First(e => e.EntityType == subjectKind).EntityId.ToString("D");
        if (subject?.Length > 500) throw new ArgumentException("Event subject is too long.");
        var correlation = publication.CorrelationId ?? publication.FactId;
        var occurred = publication.OccurredAt.ToUniversalTime();
        var envelope = new Dictionary<string, object?>
        {
            ["specversion"] = "1.0", ["id"] = id.ToString("D"), ["source"] = contract.Source,
            ["type"] = contract.Type, ["time"] = occurred, ["datacontenttype"] = "application/json",
            ["correlationid"] = correlation.ToString("D"), ["actor"] = actor, ["scopeid"] = scope.Id,
            ["data"] = publication.Data
        };
        if (subject is not null) envelope["subject"] = subject;
        if (publication.CausationId is { } causation) envelope["causationid"] = causation.ToString("D");
        var json = JsonSerializer.Serialize(envelope, EventJson.Options);
        if (Encoding.UTF8.GetByteCount(json) > MaximumEnvelopeBytes) throw new ArgumentException("Event envelope exceeds the supported size.");
        return new(id, json, Array.AsReadOnly(entities), correlation, publication.CausationId, occurred);
    }
}
