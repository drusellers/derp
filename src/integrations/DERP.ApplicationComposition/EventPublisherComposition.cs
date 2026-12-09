using DERP.Abstractions;
using DERP.Abstractions.Events;
using DERP.EventManagement;

namespace DERP.ApplicationComposition;

/// <summary>Trusted explicit composition for legacy manually constructed coordinators. Same definitions as DI; no database work.</summary>
public static class EventPublisherComposition
{
    private static readonly Lazy<EventRegistry> Registry = new(() => new(DerpModules.CreateDefinitions()));
    public static IEventPublisherFactory Create(ICurrentActor actor, IEventScopeProvider? scope = null) =>
        new PostgresEventPublisherFactory(Registry.Value, new(Registry.Value), actor, scope ?? new LocalEventScopeProvider());
}
