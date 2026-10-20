using DERP.Data;
using Microsoft.Extensions.DependencyInjection;

namespace DERP.Inventory;

public static class InventoryServiceCollectionExtensions
{
    public static IServiceCollection AddDerpInventory(
        this IServiceCollection services, Action<DerpDataOptions> configureData)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services.AddDerpDbContext<InventoryDbContext>(configureData);
    }

    public static IServiceCollection AddDerpInventory(
        this IServiceCollection services, Action<IServiceProvider, DerpDataOptions> configureData)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services.AddDerpDbContext<InventoryDbContext>(configureData);
    }
}
