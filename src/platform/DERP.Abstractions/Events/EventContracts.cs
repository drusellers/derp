using System.Data.Common;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DERP.Abstractions.Events;

public interface IDomainEvent { }
public interface IIntegrationEvent { }
public interface IExternalEvent { }
[JsonConverter(typeof(JsonStringEnumConverter<EventClassification>))]
public enum EventClassification { Domain, Integration, External }
[JsonConverter(typeof(JsonStringEnumConverter<EventContractStatus>))]
public enum EventContractStatus { Active, Deprecated, Retired }

public sealed record EventEntityReference(string EntityType, Guid EntityId);
/// <summary>Trusted host scope, never populated from administrative query/body fields. V1 supports Local only.</summary>
public sealed record EventScope(string Id, Guid? TenantId = null, Guid? LegalEntityId = null)
{
    public static EventScope Local { get; } = new("local");
    public bool IsLocal => Id == "local" && TenantId is null && LegalEntityId is null;
}
public interface IEventScopeProvider { EventScope Scope { get; } }

public sealed record EventPublication<T>(Guid FactId, T Data, DateTimeOffset OccurredAt,
    Guid? CorrelationId = null, Guid? CausationId = null, string? Subject = null,
    IReadOnlyList<EventEntityReference>? Entities = null);

/// <summary>Trusted business integration seam. Requires the caller's existing transaction; no administrative publish API.</summary>
public interface ITransactionalEventPublisher
{
    Task<Guid> Publish<T>(DbTransaction transaction, string eventType, EventPublication<T> publication, CancellationToken ct = default);
}
public interface IEventPublisherFactory
{
    ITransactionalEventPublisher ForModule<TModule>() where TModule : Modules.IModule;
}

public sealed record EventMetadata(Guid Id, string CloudEventId, string Source, string Type, string? Subject,
    DateTimeOffset OccurredAt, DateTimeOffset PublishedAt, Guid CorrelationId, Guid? CausationId, EventScope Scope);

/// <summary>A leased handler's explicit transaction and service identity; never impersonates the originating user.</summary>
public sealed record EventContext(DbTransaction Transaction, EventMetadata Event,
    IReadOnlyList<EventEntityReference> Entities, ITransactionalEventPublisher Publisher,
    ICurrentActor Actor, IOperationAuthorizer Authorizer, TimeProvider Clock);

public interface IEventHandler<in T>
{
    Task Handle(EventContext context, T data, CancellationToken ct);
}
public delegate Task EventConsumerInvoker(IServiceProvider services, EventContext context, JsonElement data, CancellationToken ct);

/// <summary>One serializer contract for registered payloads; callers cannot provide CLR type names.</summary>
public static class EventJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        MaxDepth = 32, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        Converters = { new JsonStringEnumConverter() }
    };
}
