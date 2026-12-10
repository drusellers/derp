using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DERP.Scheduling;

public static class JobServiceRegistration
{
    public static IServiceCollection AddDerpScheduling(this IServiceCollection services, JobRegistry registry)
    {
        services.TryAddSingleton(registry);
        services.TryAddSingleton(new JobWorkerOptions());
        services.TryAddSingleton<JobWorkerPrincipal>();
        services.TryAddScoped<JobExecutionIdentity>();
        services.TryAddScoped<JobAvailability>();
        services.TryAddScoped<JobCatalog>();
        services.TryAddScoped<JobOperations>();
        services.TryAddScoped<DERP.Abstractions.Scheduling.IJobScheduler>(sp => sp.GetRequiredService<JobOperations>());
        services.TryAddScoped<SchedulingExecutionStore>();
        foreach (var job in registry.Definitions.Select(d => registry.Get(d.Key)))
            services.TryAdd(ServiceDescriptor.Scoped(job.JobType, job.JobType));
        return services;
    }
}
