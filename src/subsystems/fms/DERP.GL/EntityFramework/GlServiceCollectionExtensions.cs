using DERP.Data;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DERP.GL;

public static class GlServiceCollectionExtensions
{
    public static IServiceCollection AddDerpGl(this IServiceCollection services, Action<DerpDataOptions> configureData)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddScoped<AccountMasterOperations>();
        services.TryAddScoped<JournalMaintenance>();
        services.AddScoped<GlPeriodOperations>();
        return services.AddDerpDbContext<GlDbContext>(configureData);
    }
}
