using DERP.Abstractions.Onboarding;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DERP.GL;

public static class GeneralLedgerOnboardingExtensions
{
    public static IServiceCollection AddGeneralLedgerOnboarding(this IServiceCollection services)
    {
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IOnboardingContributor, GeneralLedgerOnboarding>());
        services.TryAddScoped<GeneralLedgerDiscoveryRecorder>();
        return services;
    }
}
