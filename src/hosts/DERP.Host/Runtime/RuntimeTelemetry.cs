using DERP.Abstractions.Runtime;
using OpenTelemetry;
using OpenTelemetry.Trace;
using OpenTelemetry.Metrics;
namespace DERP.Host.Runtime;
public static class RuntimeTelemetry
{
    public static void AddRuntimeTelemetry(this IServiceCollection services,IConfiguration configuration)
    {
        var telemetry=services.AddOpenTelemetry()
            .WithTracing(traces=>traces.AddSource("DERP.Scheduling", OperationExecution.SourceName))
            .WithMetrics(metrics=>metrics.AddMeter("DERP.Scheduling"));
        if (configuration["OTEL_EXPORTER_OTLP_ENDPOINT"] is { Length: > 0 } endpoint)
        {
            if (!Uri.TryCreate(endpoint,UriKind.Absolute,out var uri) || uri.Scheme is not ("http" or "https"))
                throw new ArgumentException("OTLP endpoint must be an absolute HTTP(S) URI.");
            telemetry.UseOtlpExporter();
        }
    }
}
