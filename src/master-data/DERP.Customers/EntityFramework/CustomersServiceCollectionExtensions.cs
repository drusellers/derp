using DERP.Data;
using Microsoft.Extensions.DependencyInjection;

namespace DERP.Customers;

public static class CustomersServiceCollectionExtensions
{
    public static IServiceCollection AddDerpCustomers(
        this IServiceCollection services, Action<DerpDataOptions> configureData)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services.AddDerpDbContext<CustomersDbContext>(configureData);
    }

    public static IServiceCollection AddDerpCustomers(
        this IServiceCollection services, Action<IServiceProvider, DerpDataOptions> configureData)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services.AddDerpDbContext<CustomersDbContext>(configureData);
    }
}
