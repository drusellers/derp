using DERP.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DERP.Data;

public static class DerpDataServiceCollectionExtensions
{
    /// <summary>
    /// Registers common DERP data services without registering a DbContext.
    /// </summary>
    public static IServiceCollection AddDerpDataCore(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddSingleton<TimeProvider>(TimeProvider.System);
        services.TryAddScoped<ICurrentUser>(_ => SystemCurrentUser.Instance);
        services.TryAddScoped<ICurrentActor>(serviceProvider => serviceProvider.GetRequiredService<ICurrentUser>());
        services.TryAddScoped<AuditingSaveChangesInterceptor>();

        return services;
    }

    /// <summary>
    /// Registers a DbContext configured for the selected DERP database provider plus common interceptors.
    /// </summary>
    public static IServiceCollection AddDerpDbContext<TContext>(
        this IServiceCollection services,
        Action<DerpDataOptions> configureData)
        where TContext : DbContext
    {
        ArgumentNullException.ThrowIfNull(configureData);

        return services.AddDerpDbContext<TContext>((_, dataOptions) => configureData(dataOptions));
    }

    /// <summary>
    /// Registers a DbContext configured for the selected DERP database provider plus common interceptors.
    /// </summary>
    public static IServiceCollection AddDerpDbContext<TContext>(
        this IServiceCollection services,
        Action<IServiceProvider, DerpDataOptions> configureData)
        where TContext : DbContext
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configureData);

        services.AddDerpDataCore();

        services.AddDbContext<TContext>((serviceProvider, dbContextOptions) =>
        {
            var dataOptions = new DerpDataOptions();
            configureData(serviceProvider, dataOptions);

            dbContextOptions.UseDerpDatabase(dataOptions);
            dbContextOptions.AddInterceptors(serviceProvider.GetRequiredService<AuditingSaveChangesInterceptor>());
        });

        return services;
    }
}
