using DERP.Data;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DERP.Inventory;

public static class InventoryServiceCollectionExtensions
{
    public static IServiceCollection AddDerpInventory(
        this IServiceCollection services, Action<DerpDataOptions> configureData)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddScoped<ItemMasterOperations>();
        return services.AddDerpDbContext<InventoryDbContext>(configureData);
    }

    public static IServiceCollection AddDerpInventory(
        this IServiceCollection services, Action<IServiceProvider, DerpDataOptions> configureData)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddScoped<ItemMasterOperations>();
        return services.AddDerpDbContext<InventoryDbContext>(configureData);
    }
}
