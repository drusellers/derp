using DERP.Data;
using Microsoft.Extensions.DependencyInjection;

namespace DERP.Sales;

public static class SalesServiceCollectionExtensions
{
    public static IServiceCollection AddDerpSales(
        this IServiceCollection services, Action<DerpDataOptions> configureData)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services.AddDerpDbContext<SalesDbContext>(configureData);
    }

    public static IServiceCollection AddDerpSales(
        this IServiceCollection services, Action<IServiceProvider, DerpDataOptions> configureData)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services.AddDerpDbContext<SalesDbContext>(configureData);
    }
}
