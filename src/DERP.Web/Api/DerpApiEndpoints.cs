using DERP.Data;
using Microsoft.Extensions.Options;

namespace DERP.Web.Api;

public static class DerpApiEndpoints
{
    public static IEndpointRouteBuilder MapDerpApi(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        endpoints.MapGet("/", GetRoot)
            .WithName("GetRoot")
            .WithSummary("Returns the DERP API root document.");

        var api = endpoints.MapGroup("/api")
            .WithTags("DERP API");

        api.MapGet("/", GetRoot)
            .WithName("GetApiRoot")
            .WithSummary("Returns the DERP API root document.");

        api.MapGet("/status", GetStatus)
            .WithName("GetApiStatus")
            .WithSummary("Returns basic API status without exposing secrets.");

        api.MapGet("/schema", GetSchema)
            .WithName("GetApiSchema")
            .WithSummary("Returns the initial JSON envelope/schema conventions for DERP API responses.");

        return endpoints;
    }

    private static IResult GetRoot()
    {
        var document = ApiDocument<ApiRoot>.Create(
            new ApiRoot(
                "DERP API",
                "JSON API foundation for the DERP learning ERP.",
                [
                    "postgresql-backed hot-reloadable configuration",
                    "json response envelope",
                    "pgrest-inspired resource endpoints",
                    "kubernetes health probes",
                ]),
            new Dictionary<string, ApiLink>
            {
                ["self"] = new("/api"),
                ["status"] = new("/api/status"),
                ["schema"] = new("/api/schema"),
                ["live"] = new("/livez"),
                ["ready"] = new("/readyz"),
            });

        return TypedResults.Ok(document);
    }

    private static IResult GetStatus(IHostEnvironment environment, IOptions<DerpDataOptions> dataOptions)
    {
        var document = ApiDocument<ApiStatus>.Create(
            new ApiStatus(
                "ok",
                environment.EnvironmentName,
                new ApiDatabaseStatus(
                    "PostgreSQL",
                    !string.IsNullOrWhiteSpace(dataOptions.Value.ConnectionString))),
            new Dictionary<string, ApiLink>
            {
                ["self"] = new("/api/status"),
                ["root"] = new("/api"),
            });

        return TypedResults.Ok(document);
    }

    private static IResult GetSchema()
    {
        var document = ApiDocument<ApiSchema>.Create(
            new ApiSchema(
                "0.1",
                new ApiEnvelopeSchema(
                    "data",
                    "meta",
                    "links",
                    "error",
                    "camelCase"),
                []),
            new Dictionary<string, ApiLink>
            {
                ["self"] = new("/api/schema"),
                ["root"] = new("/api"),
            });

        return TypedResults.Ok(document);
    }
}
