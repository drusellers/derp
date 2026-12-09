namespace DERP.EventManagement;

public sealed class EventMessage
{
    public Guid Id { get; set; }
    public string CloudEventId { get; set; } = "";
    public string Source { get; set; } = "";
    public string Type { get; set; } = "";
    public string? Subject { get; set; }
    public DateTimeOffset OccurredAt { get; set; }
    public DateTimeOffset PublishedAt { get; set; }
    public ulong PublishedTransaction { get; set; }
    public Guid CorrelationId { get; set; }
    public Guid? CausationId { get; set; }
    public string ScopeId { get; set; } = "local";
    public Guid? TenantId { get; set; }
    public Guid? LegalEntityId { get; set; }
    public string Envelope { get; set; } = "";
}
public sealed class EventSubscription
{
    public Guid Id { get; set; }
    public string SubscriptionKey { get; set; } = "";
    public string EventType { get; set; } = "";
    public string ConsumerModule { get; set; } = "";
    public bool Registered { get; set; }
    public bool Enabled { get; set; } = true;
    public int MaxAttempts { get; set; } = 5;
    public int LeaseSeconds { get; set; } = 60;
    public Guid Revision { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}
public sealed class EventDelivery
{
    public Guid Id { get; set; }
    public Guid EventId { get; set; }
    public Guid SubscriptionId { get; set; }
    public string Status { get; set; } = "pending";
    public DateTimeOffset AvailableAt { get; set; }
    public int AttemptCount { get; set; }
    /// <summary>Absolute lifetime attempt ceiling. Redrive grants a new budget without reusing attempt numbers.</summary>
    public int AttemptLimit { get; set; }
    public string? LeaseOwner { get; set; }
    public Guid? LeaseToken { get; set; }
    public DateTimeOffset? LeaseExpiresAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public string? LastError { get; set; }
    public Guid Revision { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}
public sealed class EventDeliveryAttempt
{
    public Guid Id { get; set; }
    public Guid DeliveryId { get; set; }
    public int AttemptNumber { get; set; }
    public string WorkerId { get; set; } = "";
    public Guid LeaseToken { get; set; }
    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public string Outcome { get; set; } = "processing";
    public string? ErrorType { get; set; }
    public string? ErrorMessage { get; set; }
}
public sealed class EventEntityLink
{
    public Guid EventId { get; set; }
    public string EntityType { get; set; } = "";
    public Guid EntityId { get; set; }
}
public sealed class EventOperation
{
    public Guid Id { get; set; }
    public string ScopeId { get; set; } = "local";
    public string Operation { get; set; } = "";
    public string Actor { get; set; } = "";
    public string Reason { get; set; } = "";
    public string RequestHash { get; set; } = "";
    public string ResultJson { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
}
public sealed class EventRegistryState
{
    public int Id { get; set; } = 1;
    public int ManifestVersion { get; set; }
    public string Fingerprint { get; set; } = "";
    public DateTimeOffset UpdatedAt { get; set; }
}
