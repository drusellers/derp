using DERP.Data;
using Microsoft.Extensions.DependencyInjection;

namespace DERP.Purchasing;

public static class PurchasingServiceCollectionExtensions
{
    public static IServiceCollection AddDerpPurchasing(
        this IServiceCollection services, Action<DerpDataOptions> configureData)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services.AddDerpDbContext<PurchasingDbContext>(configureData);
    }

    public static IServiceCollection AddDerpPurchasing(
        this IServiceCollection services, Action<IServiceProvider, DerpDataOptions> configureData)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services.AddDerpDbContext<PurchasingDbContext>(configureData);
    }
}
