using DERP.FunctionalDesign;

namespace DERP.Web.Api;

public static class FunctionalDesignApiEndpoints
{
    public static IEndpointRouteBuilder MapFunctionalDesignApi(this IEndpointRouteBuilder endpoints)
    {
        var api = endpoints.MapGroup("/api/functional-design").WithTags("Functional design");
        api.AddEndpointFilter<OperationHttpFilter>();
        api.MapGet("/definitions", () => Results.Ok(ApiDocument<object>.Create(DesignCatalog.All.Select(d => new { d.Header, d.Hash }))));
        api.MapGet("/definitions/{id}/{version:int}", (string id, int version) =>
            Results.Ok(ApiDocument<object>.Create(DesignCatalog.Get(id, version))));
        api.MapGet("/graphs/{verb}", (string verb, int? version) => Results.Ok(ApiDocument<object>.Create(DesignGraphs.Get(verb, version ?? 1))));
        api.MapGet("/sessions", async (int? limit, int? offset, FunctionalDesignOperations design, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await design.List(limit ?? 50, offset ?? 0, ct))));
        api.MapPost("/sessions", async (CreateDesign request, FunctionalDesignOperations design, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await design.Create(request, ct))));
        api.MapGet("/sessions/{id:guid}", async (Guid id, FunctionalDesignOperations design, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await design.Detail(id, ct))));
        api.MapGet("/sessions/{id:guid}/markdown", async (Guid id, FunctionalDesignOperations design, CancellationToken ct) =>
            Results.Text(await design.Export(id, ct), "text/markdown; charset=utf-8"));
        api.MapPost("/sessions/{id:guid}/answers", async (Guid id, SaveDesignAnswers request, FunctionalDesignOperations design, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await design.SaveAnswers(id, request, ct))));
        api.MapPost("/sessions/{id:guid}/import", async (Guid id, ImportDesignAnswers request, FunctionalDesignOperations design, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await design.Import(id, request, ct))));
        api.MapGet("/sessions/{id:guid}/plan", async (Guid id, FunctionalDesignOperations design, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await design.Preview(id, ct))));
        api.MapPost("/sessions/{id:guid}/apply", async (Guid id, ApplyDesign request, FunctionalDesignOperations design, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await design.Apply(id, request, ct))));
        return endpoints;
    }
}
