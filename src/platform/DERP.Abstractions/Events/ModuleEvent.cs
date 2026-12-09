using DERP.Abstractions.Modules;
using System.Text.Json;

namespace DERP.Abstractions.Events;

/// <summary>Code-first, typed event declarations. No handler names from storage, reflection scanning or documentation lists.</summary>
public static class ModuleEvent
{
    public static ModuleEventDefinition Publishes<T>(string type, string name, string description,
        string? subjectType = null, string[]? entityTypes = null,
        EventClassification classification = EventClassification.Integration, EventContractStatus status = EventContractStatus.Active) =>
        new(type, true)
        {
            PayloadType = typeof(T), DisplayName = name, Description = description,
            SubjectType = subjectType, EntityTypes = Array.AsReadOnly(entityTypes ?? []),
            Classification = classification, Status = status
        };

    public static ModuleEventDefinition Consumes<T, THandler>(string type, string subscriptionKey,
        int maxAttempts = 5, int leaseSeconds = 60) where THandler : IEventHandler<T> => new(type, false, subscriptionKey)
    {
        PayloadType = typeof(T), HandlerType = typeof(THandler), MaxAttempts = maxAttempts,
        LeaseDuration = TimeSpan.FromSeconds(leaseSeconds),
        Invoke = async (services, context, data, ct) =>
        {
            var handler = services.GetService(typeof(THandler)) as IEventHandler<T>
                ?? throw new InvalidOperationException("Registered event handler is unavailable in this host.");
            var payload = data.Deserialize<T>(EventJson.Options) ?? throw new InvalidOperationException("Registered event payload was null.");
            await handler.Handle(context, payload, ct);
        }
    };
}
