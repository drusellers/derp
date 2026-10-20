using DERP.Data;
using Microsoft.Extensions.DependencyInjection;

namespace DERP.Vendors;

public static class VendorsServiceCollectionExtensions
{
    public static IServiceCollection AddDerpVendors(
        this IServiceCollection services, Action<DerpDataOptions> configureData)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services.AddDerpDbContext<VendorsDbContext>(configureData);
    }

    public static IServiceCollection AddDerpVendors(
        this IServiceCollection services, Action<IServiceProvider, DerpDataOptions> configureData)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services.AddDerpDbContext<VendorsDbContext>(configureData);
    }
}
