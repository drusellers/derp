using DERP.Configuration;
using DERP.EventManagement;
using Microsoft.Extensions.Configuration;

namespace DERP.ApplicationComposition;

/// <summary>Same database → environment → command-line precedence, without accounting/HTTP host dependencies.</summary>
public static class EventHostConfiguration
{
    public static IConfigurationBuilder AddEventRuntimeOverrides(this IConfigurationBuilder builder, string connection,
        string? environment, string[] args) => builder.AddDerpDatabaseConfiguration(o =>
        {
            o.ConnectionString = connection; o.EnvironmentName = environment; o.Optional = true;
            o.ReloadOnChange = false; // Runtime identity/policy is snapshotted at startup, never changed under an active lease.
        }).AddEnvironmentVariables().AddCommandLine(args);

    public static EventWorkerOptions WorkerOptions(IConfiguration configuration)
    {
        return EventWorkerConfiguration.Read(configuration).Options;
    }
}
