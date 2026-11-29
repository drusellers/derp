using DERP.Web.Api;
using DERP.Web.Logging;
using Serilog.Events;

namespace DERP.Web.Operations;

public static class SystemLogEndpoints
{
    public static IEndpointRouteBuilder MapDerpSystemEndpoints(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        var system = endpoints.MapGroup("/api/system")
            .WithTags("DERP System");

        system.MapGet("/logs", GetLogConfiguration)
            .WithName("GetSystemLogConfiguration")
            .WithSummary("Returns the current dynamic Serilog log levels.")
            .AsPlatformEndpoint("Runtime logging administration, not a business resource.");

        system.MapPost("/logs", UpdateLogLevel)
            .WithName("UpdateSystemLogLevel")
            .WithSummary("Updates a dynamic Serilog log level switch.")
            .AsPlatformEndpoint("Runtime logging administration, not a business resource.");

        return endpoints;
    }

    private static IResult GetLogConfiguration(DerpLogLevelSwitches logLevelSwitches)
    {
        var document = ApiDocument<SystemLogConfiguration>.Create(
            CreateLogConfiguration(logLevelSwitches),
            new Dictionary<string, ApiLink>
            {
                ["self"] = new("/api/system/logs"),
            });

        return TypedResults.Ok(document);
    }

    private static IResult UpdateLogLevel(UpdateLogLevelRequest request, DerpLogLevelSwitches logLevelSwitches)
    {
        if (!DerpLogLevelSwitches.TryParseLevel(request.Level, out var level))
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                [nameof(UpdateLogLevelRequest.Level)] =
                [
                    $"Level must be one of: {string.Join(", ", DerpLogLevelSwitches.ValidLevelNames)}.",
                ],
            });
        }

        var source = DerpLogLevelSwitches.NormalizeSource(request.Source);
        if (!logLevelSwitches.TrySetLevel(source, level))
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                [nameof(UpdateLogLevelRequest.Source)] =
                [
                    $"Unknown log source '{source}'. Use one of: {string.Join(", ", logLevelSwitches.GetLevels().Select(logLevel => logLevel.Source))}.",
                ],
            });
        }

        Serilog.Log.Information("Changed {LogSource} minimum log level to {LogLevel}", source, level);

        var document = ApiDocument<SystemLogConfiguration>.Create(
            CreateLogConfiguration(logLevelSwitches),
            new Dictionary<string, ApiLink>
            {
                ["self"] = new("/api/system/logs"),
            });

        return TypedResults.Ok(document);
    }

    private static SystemLogConfiguration CreateLogConfiguration(DerpLogLevelSwitches logLevelSwitches) =>
        new(
            DerpLogLevelSwitches.ValidLevelNames,
            logLevelSwitches.GetLevels()
                .Select(logLevel => new SystemLogLevel(logLevel.Source, logLevel.Level.ToString(), logLevel.IsDefault))
                .ToArray());
}

public sealed record SystemLogConfiguration(IReadOnlyList<string> AllowedLevels, IReadOnlyList<SystemLogLevel> MinimumLevels);

public sealed record SystemLogLevel(string Source, string Level, bool IsDefault);

public sealed record UpdateLogLevelRequest(string? Source, string? Level);
