using DERP.Data;
using Microsoft.Extensions.DependencyInjection;

namespace DERP.Locations;

public static class LocationsServiceCollectionExtensions
{
    public static IServiceCollection AddDerpLocations(
        this IServiceCollection services, Action<DerpDataOptions> configureData)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services.AddDerpDbContext<LocationsDbContext>(configureData);
    }

    public static IServiceCollection AddDerpLocations(
        this IServiceCollection services, Action<IServiceProvider, DerpDataOptions> configureData)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services.AddDerpDbContext<LocationsDbContext>(configureData);
    }
}
