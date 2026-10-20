using DERP.Data;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DERP.Configuration;

public static class ConfigurationServiceCollectionExtensions
{
    public static IServiceCollection AddDerpConfiguration(
        this IServiceCollection services,
        Action<DerpDataOptions> configureData)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configureData);

        services.AddDerpDbContext<ConfigurationDbContext>(configureData);
        services.TryAddScoped<IDerpConfigurationStore, DerpConfigurationStore>();

        return services;
    }

    public static IServiceCollection AddDerpConfiguration(
        this IServiceCollection services,
        Action<IServiceProvider, DerpDataOptions> configureData)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configureData);

        services.AddDerpDbContext<ConfigurationDbContext>(configureData);
        services.TryAddScoped<IDerpConfigurationStore, DerpConfigurationStore>();

        return services;
    }
}
