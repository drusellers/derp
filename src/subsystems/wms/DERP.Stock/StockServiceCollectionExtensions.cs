using DERP.Data;
using Microsoft.Extensions.DependencyInjection;

namespace DERP.Stock;

public static class StockServiceCollectionExtensions
{
    /// <summary>Registers the read context with shared audit/concurrency. Register NpgsqlDataSource and IOperationAuthorizer for commands.</summary>
    public static IServiceCollection AddDerpStock(this IServiceCollection services, Action<DerpDataOptions> configureData)
    {
        services.AddDerpDbContext<StockDbContext>(configureData);
        services.AddScoped<StockOperations>();
        return services;
    }
}
