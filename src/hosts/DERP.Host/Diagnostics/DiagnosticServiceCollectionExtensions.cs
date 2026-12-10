using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DERP.Web.Diagnostics;

public static class DiagnosticServiceCollectionExtensions
{
    public static IServiceCollection AddLocalDiagnostics(this IServiceCollection services, IConfiguration bootstrap)
    {
        services.AddOptions<DiagnosticOptions>()
            .Bind(bootstrap.GetSection("UiDiagnostics"))
            .PostConfigure(options => options.Enabled = bootstrap.GetValue("DERP_UI_DIAGNOSTICS", false))
            .Validate(o => o.MaximumTraces is >= 1 and <= 5000 && o.MaximumSpans is >= 1 and <= 5000
                && o.Retention >= TimeSpan.FromSeconds(1) && o.Retention <= TimeSpan.FromHours(1), "Invalid diagnostic capture limits.")
            .ValidateOnStart();
        services.TryAddSingleton(TimeProvider.System);
        services.AddDataProtection();
        services.AddSingleton<DiagnosticAccess>();
        services.AddSingleton<TraceStore>();
        services.AddSingleton<TraceCollector>();
        services.AddHostedService(sp => sp.GetRequiredService<TraceCollector>());
        return services;
    }
}
