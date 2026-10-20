using DERP.Data;
using Microsoft.Extensions.DependencyInjection;

namespace DERP.Payables;

public static class PayablesServiceCollectionExtensions
{
    public static IServiceCollection AddDerpPayables(this IServiceCollection services, Action<DerpDataOptions> configureData) =>
        services.AddDerpDbContext<PayablesDbContext>(configureData);
}
