using System.Text.Json;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace DERP.Web.Health;

public static class HealthCheckResponseWriter
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static async Task WriteAsync(HttpContext httpContext, HealthReport report)
    {
        httpContext.Response.ContentType = "application/health+json";

        var response = new HealthResponse(
            report.Status.ToString(),
            report.TotalDuration.TotalMilliseconds,
            report.Entries.Select(entry => new HealthCheckResponse(
                    entry.Key,
                    entry.Value.Status.ToString(),
                    entry.Value.Description,
                    entry.Value.Duration.TotalMilliseconds,
                    entry.Value.Tags.Order().ToArray()))
                .OrderBy(entry => entry.Name)
                .ToArray());

        await httpContext.Response.WriteAsync(JsonSerializer.Serialize(response, JsonOptions));
    }

    private sealed record HealthResponse(string Status, double TotalDurationMilliseconds, IReadOnlyList<HealthCheckResponse> Checks);

    private sealed record HealthCheckResponse(
        string Name,
        string Status,
        string? Description,
        double DurationMilliseconds,
        IReadOnlyList<string> Tags);
}
