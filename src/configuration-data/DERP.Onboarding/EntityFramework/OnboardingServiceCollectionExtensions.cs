using DERP.Abstractions.Onboarding;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DERP.Onboarding;

public static class OnboardingServiceCollectionExtensions
{
    public static IServiceCollection AddDerpOnboarding(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<OnboardingCatalog>();
        services.AddScoped<IOnboardingService, OnboardingService>();
        // Deliberately require host-provided company authorization and resource authorization.
        return services;
    }
}
