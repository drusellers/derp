using DERP.Abstractions.Events;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DERP.EventManagement;

public static class EventServiceRegistration
{
    /// <summary>Explicit registered contracts/handlers, independent of host transport. No database work at registration.</summary>
    public static IServiceCollection AddDerpEventManagement(this IServiceCollection services, EventRegistry registry)
    {
        services.TryAddSingleton(registry);
        services.AddLogging();
        services.TryAddSingleton<EventRegistryReconciler>();
        services.TryAddSingleton(new EventWorkerOptions());
        services.TryAddSingleton<EventWorkerPrincipal>();
        services.TryAddSingleton<EventWorkerHealth>();
        services.TryAddScoped<EventExecutionIdentity>();
        services.TryAddScoped<EventDeliveryQueue>();
        services.TryAddScoped<EventConsumerExecutor>();
        services.TryAddScoped<EventDispatcher>();
        services.TryAddScoped<EventCatalog>();
        services.TryAddScoped<EventQueries>();
        services.TryAddScoped<EventOperations>();
        services.TryAddScoped<IEventResourceVisibility, DenyEventResourceVisibility>();
        services.TryAddScoped<IEventScopeProvider, LocalEventScopeProvider>();
        services.TryAddScoped<PostgresEventPublisherFactory>();
        services.TryAddScoped<IEventPublisherFactory>(p => p.GetRequiredService<PostgresEventPublisherFactory>());
        foreach (var handler in registry.Subscriptions.Select(s => s.HandlerType).Distinct())
            services.TryAdd(ServiceDescriptor.Scoped(handler, handler));
        return services;
    }
}
