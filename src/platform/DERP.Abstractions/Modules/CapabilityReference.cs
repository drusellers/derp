using System.Text.Json.Serialization;

namespace DERP.Abstractions.Modules;

/// <summary>Refers to an event declaration owned by the operation's module. A subscription key denotes consumption.</summary>
public sealed record ModuleOperationEventReference(string EventType,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? SubscriptionKey = null)
{
    public string Relationship => SubscriptionKey is null ? "publishes" : "consumes";
}

/// <summary>Host-independent reference export, derived from registered module definitions. No execution or readiness claim.</summary>
public sealed record CapabilityReference(int SchemaVersion, IReadOnlyList<CapabilityReferenceModule> Modules,
    IReadOnlyList<CapabilityReferenceEntry> Capabilities);

public sealed record CapabilityReferenceModule(string ModuleKey, string ShortKey, string Name,
    int AdoptedOperations, int UnadoptedOperations, int InfrastructureOperations);

public sealed record CapabilityReferenceEntry(string ModuleKey, BusinessCapabilityDefinition Capability,
    IReadOnlyList<CapabilityOperationReference> Operations);

public sealed record CapabilityOperationReference(string OperationId, string Name,
    [property: JsonConverter(typeof(JsonStringEnumConverter<ModuleOperationKind>))] ModuleOperationKind Kind,
    IReadOnlyList<CapabilityPermissionReference> Permissions, IReadOnlyList<ModuleOperationEventReference> Events);

public sealed record CapabilityPermissionReference(string ModuleKey, string Id, string Description);
