using DERP.Data;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DERP.Vendors;

public static class VendorsServiceCollectionExtensions
{
    public static IServiceCollection AddDerpVendors(
        this IServiceCollection services, Action<DerpDataOptions> configureData)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddScoped<VendorMasterOperations>();
        return services.AddDerpDbContext<VendorsDbContext>(configureData);
    }

    public static IServiceCollection AddDerpVendors(
        this IServiceCollection services, Action<IServiceProvider, DerpDataOptions> configureData)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddScoped<VendorMasterOperations>();
        return services.AddDerpDbContext<VendorsDbContext>(configureData);
    }
}
