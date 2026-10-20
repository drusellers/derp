using Microsoft.Extensions.Hosting;
using Serilog;
using Serilog.Events;
using Serilog.Formatting;
using Serilog.Formatting.Compact;

namespace DERP.Web.Logging;

public static class SerilogConfiguration
{
    public const string DevelopmentConsoleOutputTemplate =
        "[{Timestamp:HH:mm:ss} {Level:u3}] {SourceContext} {Message:lj}{NewLine}{Exception}";

    public static void Configure(
        LoggerConfiguration loggerConfiguration,
        IConfiguration configuration,
        IHostEnvironment environment,
        DerpLogLevelSwitches logLevelSwitches)
    {
        ArgumentNullException.ThrowIfNull(loggerConfiguration);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentNullException.ThrowIfNull(logLevelSwitches);

        logLevelSwitches.ApplyConfiguration(configuration);

        loggerConfiguration
            .MinimumLevel.ControlledBy(logLevelSwitches.Default)
            .Enrich.FromLogContext();

        foreach (var registration in logLevelSwitches.GetOverrideRegistrations())
        {
            loggerConfiguration.MinimumLevel.Override(registration.Source, registration.Switch);
        }

        var productionFormatter = CreateProductionConsoleFormatter(environment);
        if (productionFormatter is not null)
        {
            loggerConfiguration.WriteTo.Console(productionFormatter);
            return;
        }

        loggerConfiguration.WriteTo.Console(outputTemplate: DevelopmentConsoleOutputTemplate);
    }

    public static LogEventLevel GetRequestLogLevel(HttpContext httpContext, double elapsedMilliseconds, Exception? exception)
    {
        if (exception is not null || httpContext.Response.StatusCode > 499)
        {
            return LogEventLevel.Error;
        }

        return IsHealthProbePath(httpContext.Request.Path)
            ? LogEventLevel.Debug
            : LogEventLevel.Information;
    }

    public static ITextFormatter? CreateProductionConsoleFormatter(IHostEnvironment environment) =>
        environment.IsProduction() ? new RenderedCompactJsonFormatter() : null;

    private static bool IsHealthProbePath(PathString path) =>
        path.StartsWithSegments("/livez") ||
        path.StartsWithSegments("/readyz") ||
        path.StartsWithSegments("/healthz") ||
        path.StartsWithSegments("/health");
}
