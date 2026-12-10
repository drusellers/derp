using DERP.Data;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DERP.IAM;

public static class IamServiceCollectionExtensions
{
    public static IServiceCollection AddLocalAuthentication(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddScoped<IamAuthentication>();
        services.TryAddScoped<IEngineAuthenticationState>(sp => sp.GetRequiredService<IamAuthentication>());
        return services;
    }

    public static IServiceCollection AddDerpIam(
        this IServiceCollection services,
        Action<DerpDataOptions> configureData)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configureData);

        services.AddDerpDbContext<IamDbContext>(configureData);
        services.TryAddScoped<ILocalIdentityStore, LocalIdentityStore>();

        return services;
    }

    public static IServiceCollection AddDerpIam(
        this IServiceCollection services,
        Action<IServiceProvider, DerpDataOptions> configureData)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configureData);

        services.AddDerpDbContext<IamDbContext>(configureData);
        services.TryAddScoped<ILocalIdentityStore, LocalIdentityStore>();

        return services;
    }
}
