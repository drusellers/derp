using DERP.Data;
using Microsoft.Extensions.DependencyInjection;

namespace DERP.GL;

public static class GlServiceCollectionExtensions
{
    public static IServiceCollection AddDerpGl(this IServiceCollection services, Action<DerpDataOptions> configureData)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddScoped<GlPeriodOperations>();
        return services.AddDerpDbContext<GlDbContext>(configureData);
    }
}
