using DERP.Data;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DERP.Customers;

public static class CustomersServiceCollectionExtensions
{
    public static IServiceCollection AddDerpCustomers(
        this IServiceCollection services, Action<DerpDataOptions> configureData)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddScoped<CustomerMasterOperations>();
        return services.AddDerpDbContext<CustomersDbContext>(configureData);
    }

    public static IServiceCollection AddDerpCustomers(
        this IServiceCollection services, Action<IServiceProvider, DerpDataOptions> configureData)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddScoped<CustomerMasterOperations>();
        return services.AddDerpDbContext<CustomersDbContext>(configureData);
    }
}
