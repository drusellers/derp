using DERP.Data;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DERP.Warehouse;

public static class WarehouseServiceCollectionExtensions
{
    public static IServiceCollection AddDerpWarehouse(
        this IServiceCollection services, Action<DerpDataOptions> configureData)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddScoped<WarehouseMasterOperations>();
        services.AddScoped<WarehouseOperations>();
        return services.AddDerpDbContext<WarehouseDbContext>(configureData);
    }

    public static IServiceCollection AddDerpWarehouse(
        this IServiceCollection services, Action<IServiceProvider, DerpDataOptions> configureData)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddScoped<WarehouseMasterOperations>();
        services.AddScoped<WarehouseOperations>();
        return services.AddDerpDbContext<WarehouseDbContext>(configureData);
    }
}
