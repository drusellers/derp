using DERP.Data;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DERP.Purchasing;

public static class PurchasingServiceCollectionExtensions
{
    public static IServiceCollection AddDerpPurchasing(
        this IServiceCollection services, Action<DerpDataOptions> configureData)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services.AddDerpPurchasing((_, options) => configureData(options));
    }

    public static IServiceCollection AddDerpPurchasing(
        this IServiceCollection services, Action<IServiceProvider, DerpDataOptions> configureData)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddScoped<ItemOpenPurchaseOrdersInquiry>();
        return services.AddDerpDbContext<PurchasingDbContext>(configureData);
    }
}
