using System.Collections.Frozen;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using DERP.Abstractions.Events;
using DERP.Abstractions.Modules;
using DERP.ModuleManagement;

namespace DERP.EventManagement;

public sealed record EventContract(string Type, string DisplayName, string Description, int Version,
    EventClassification Classification, EventContractStatus Status, string OwnerModule,
    string Source, string? SubjectType, IReadOnlyList<string> EntityTypes, JsonElement Schema,
    [property: System.Text.Json.Serialization.JsonIgnore] Type PayloadType)
{
    public string PayloadContract => PayloadType.FullName ?? PayloadType.Name;
}
public sealed record EventSubscriptionDefinition(string Key, string EventType, string ConsumerModule, int MaxAttempts,
    TimeSpan LeaseDuration, [property: System.Text.Json.Serialization.JsonIgnore] Type HandlerType,
    [property: System.Text.Json.Serialization.JsonIgnore] EventConsumerInvoker Invoke)
{
    public string HandlerContract => HandlerType.FullName ?? HandlerType.Name;
}
public sealed record EventTopologyEdge(string Publisher, string Consumer, string EventType, string SubscriptionKey);
public sealed record ModuleEventSurface(string ModuleId, IReadOnlyList<EventContract> Publishes,
    IReadOnlyList<EventSubscriptionDefinition> Consumes);

/// <summary>Immutable code-owned contracts. Stored subscription rows never select a CLR type or delegate.</summary>
public sealed class EventRegistry
{
    public const int ManifestVersion = 1;
    private readonly FrozenDictionary<string, EventContract> contracts;
    private readonly FrozenDictionary<string, EventSubscriptionDefinition> subscriptions;
    private readonly FrozenDictionary<Type, string> moduleTypes;
    private readonly FrozenDictionary<string, ModuleDefinition> modules;
    public IReadOnlyList<EventContract> Contracts { get; }
    public IReadOnlyList<EventSubscriptionDefinition> Subscriptions { get; }
    public string Fingerprint { get; }

    public EventRegistry(IEnumerable<IModule> registrations)
    {
        var entries = registrations.ToArray();
        var moduleRegistry = new ModuleRegistry(entries);
        modules = moduleRegistry.All.ToFrozenDictionary(m => m.QualifiedKey, StringComparer.Ordinal);
        if (entries.Select(m => m.GetType()).Distinct().Count() != entries.Length) throw new ArgumentException("A module CLR type must have one registered identity.");
        moduleTypes = entries.ToFrozenDictionary(m => m.GetType(), m => m.Definition.QualifiedKey);
        var publishes = new Dictionary<string, EventContract>(StringComparer.Ordinal);
        foreach (var module in moduleRegistry.All)
        foreach (var entry in module.Events.Where(e => e.Publishes))
        {
            ValidateType(entry.EventType);
            if (entry.PayloadType is null || entry.PayloadType == typeof(object) || entry.PayloadType == typeof(JsonElement)
                || entry.PayloadType.IsAbstract || entry.PayloadType.IsInterface || entry.PayloadType.ContainsGenericParameters
                || Nullable.GetUnderlyingType(entry.PayloadType) is not null || string.IsNullOrWhiteSpace(entry.DisplayName) || entry.DisplayName.Length > 200
                || string.IsNullOrWhiteSpace(entry.Description) || entry.Description.Length > 4000
                || !Enum.IsDefined(entry.Classification) || !Enum.IsDefined(entry.Status)) throw new ArgumentException("Event publication requires typed, bounded contract metadata.");
            if (typeof(IDomainEvent).IsAssignableFrom(entry.PayloadType) && entry.Classification != EventClassification.Domain
                || typeof(IIntegrationEvent).IsAssignableFrom(entry.PayloadType) && entry.Classification != EventClassification.Integration
                || typeof(IExternalEvent).IsAssignableFrom(entry.PayloadType) && entry.Classification != EventClassification.External)
                throw new ArgumentException("Event marker and classification disagree.");
            if (entry.EntityTypes.Distinct(StringComparer.Ordinal).Count() != entry.EntityTypes.Count || entry.EntityTypes.Count > 32)
                throw new ArgumentException("Event entity types must be unique and bounded.");
            foreach (var entity in entry.EntityTypes) ValidateEntityType(entity);
            if (entry.SubjectType is { } subject && !entry.EntityTypes.Contains(subject, StringComparer.Ordinal))
                throw new ArgumentException("Event subject type must be a declared related entity type.");
            var version = int.Parse(entry.EventType[(entry.EventType.LastIndexOf('.') + 2)..]);
            var contract = new EventContract(entry.EventType, entry.DisplayName, entry.Description, version,
                entry.Classification, entry.Status, module.QualifiedKey, "/derp/" + module.QualifiedKey.Replace('.', '/'),
                entry.SubjectType, Array.AsReadOnly(entry.EntityTypes.ToArray()), ModuleSchemas.Export(entry.PayloadType), entry.PayloadType);
            if (!publishes.TryAdd(entry.EventType, contract)) throw new ArgumentException("An event contract must have one authoritative originating module in V1.");
        }
        var consumes = new Dictionary<string, EventSubscriptionDefinition>(StringComparer.Ordinal);
        foreach (var module in moduleRegistry.All)
        foreach (var entry in module.Events.Where(e => !e.Publishes))
        {
            if (!publishes.TryGetValue(entry.EventType, out var contract) || contract.PayloadType != entry.PayloadType)
                throw new ArgumentException("Consumer requires a matching registered publisher and payload contract.");
            if (entry.SubscriptionKey is null || !Regex.IsMatch(entry.SubscriptionKey, "^[a-z][a-z0-9.-]{0,199}$")
                || entry.MaxAttempts is < 1 or > 100 || entry.LeaseDuration < TimeSpan.FromSeconds(1)
                || entry.LeaseDuration > TimeSpan.FromHours(1) || entry.HandlerType is null || entry.Invoke is null)
                throw new ArgumentException("Subscription requires a stable key, typed handler and bounded attempts/lease policy.");
            if (contract.Classification == EventClassification.Domain) throw new ArgumentException("Domain events are not PostgreSQL queue subscriptions.");
            if (!consumes.TryAdd(entry.SubscriptionKey, new(entry.SubscriptionKey, entry.EventType, module.QualifiedKey,
                entry.MaxAttempts, entry.LeaseDuration, entry.HandlerType, entry.Invoke))) throw new ArgumentException("Subscription keys must be unique.");
        }
        Contracts = Array.AsReadOnly(publishes.Values.OrderBy(c => c.Type, StringComparer.Ordinal).ToArray());
        Subscriptions = Array.AsReadOnly(consumes.Values.OrderBy(c => c.Key, StringComparer.Ordinal).ToArray());
        contracts = publishes.ToFrozenDictionary(StringComparer.Ordinal);
        subscriptions = consumes.ToFrozenDictionary(StringComparer.Ordinal);
        var material = string.Join('\n', Contracts.Select(c => $"{c.Type}|{c.OwnerModule}|{c.Classification}|{c.Status}|{c.PayloadContract}|{c.SubjectType}|{string.Join(',', c.EntityTypes.Order(StringComparer.Ordinal))}|{c.Schema.GetRawText()}")
            .Concat(Subscriptions.Select(s => $"{s.Key}|{s.EventType}|{s.ConsumerModule}|{s.MaxAttempts}|{s.LeaseDuration.Ticks}|{s.HandlerContract}")));
        Fingerprint = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(material)));
    }

    public EventContract Get(string type) => contracts.GetValueOrDefault(type) ?? throw new KeyNotFoundException("Event contract was not found.");
    public EventSubscriptionDefinition Subscription(string key) => subscriptions.GetValueOrDefault(key) ?? throw new KeyNotFoundException("Subscription declaration was not found.");
    public string ModuleFor(Type moduleType) => moduleTypes.GetValueOrDefault(moduleType) ?? throw new InvalidOperationException("Publisher module is not registered.");
    public IReadOnlyList<ModuleEventSurface> Modules() => Array.AsReadOnly(modules.Keys.Order(StringComparer.Ordinal).Select(Module).ToArray());
    public ModuleEventSurface Module(string module)
    {
        var definition = modules.GetValueOrDefault(module) ?? modules.Values.SingleOrDefault(m => m.Key == module || m.AssemblyName == module)
            ?? throw new KeyNotFoundException("Event module was not found.");
        return new(definition.QualifiedKey, Array.AsReadOnly(Contracts.Where(c => c.OwnerModule == definition.QualifiedKey).ToArray()),
            Array.AsReadOnly(Subscriptions.Where(s => s.ConsumerModule == definition.QualifiedKey).ToArray()));
    }
    public IReadOnlyList<EventTopologyEdge> Topology() => Array.AsReadOnly(Subscriptions.Select(s =>
        new EventTopologyEdge(Get(s.EventType).OwnerModule, s.ConsumerModule, s.EventType, s.Key)).ToArray());

    public static void ValidateType(string type)
    {
        if (string.IsNullOrWhiteSpace(type) || type.Length > 200 || !Regex.IsMatch(type, "^[a-z][a-z0-9]*(?:-[a-z0-9]+)*(?:\\.[a-z][a-z0-9]*(?:-[a-z0-9]+)*)+\\.v[1-9][0-9]{0,5}$"))
            throw new ArgumentException("Use a versioned namespaced kebab-case event type.");
    }
    public static void ValidateEntityType(string type)
    {
        if (string.IsNullOrWhiteSpace(type) || type.Length > 120 || !Regex.IsMatch(type, "^[a-z][a-z0-9-]*(?:\\.[a-z][a-z0-9-]*)+$")) throw new ArgumentException("Invalid structured event entity type.");
    }
}
