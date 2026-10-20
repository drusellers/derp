using DERP.Data;
using Microsoft.Extensions.DependencyInjection;

namespace DERP.Receivables;

public static class ReceivablesServiceCollectionExtensions
{
    public static IServiceCollection AddDerpReceivables(this IServiceCollection services, Action<DerpDataOptions> configureData) =>
        services.AddDerpDbContext<ReceivablesDbContext>(configureData);
}
