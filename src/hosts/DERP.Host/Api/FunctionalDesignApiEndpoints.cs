using DERP.FunctionalDesign;

namespace DERP.Web.Api;

public static class FunctionalDesignApiEndpoints
{
    public static IEndpointRouteBuilder MapFunctionalDesignApi(this IEndpointRouteBuilder endpoints)
    {
        var api = endpoints.MapGroup("/api/functional-design").WithTags("Functional design");
        api.AddEndpointFilter<OperationHttpFilter>();
        api.MapGet("/definitions", () => Results.Ok(ApiDocument<object>.Create(DesignCatalog.All.Select(d => new { d.Header, d.Hash })))).WithResource("functional-design.definitions", "list", "read");
        api.MapGet("/definitions/{id}/{version:int}", (string id, int version) =>
            Results.Ok(ApiDocument<object>.Create(DesignCatalog.Get(id, version)))).WithResource("functional-design.definitions", "show", "read");
        api.MapGet("/graphs/{verb}", (string verb, int? version) => Results.Ok(ApiDocument<object>.Create(DesignGraphs.Get(verb, version ?? 1)))).WithResource("functional-design.definitions", "graphs", "read");
        api.MapGet("/sessions", async (int? limit, int? offset, FunctionalDesignOperations design, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await design.List(limit ?? 50, offset ?? 0, ct)))).WithResource("functional-design.sessions", "list", "read");
        api.MapPost("/sessions", async (CreateDesign request, FunctionalDesignOperations design, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await design.Create(request, ct)))).WithResource("functional-design.sessions", "create", "write", ["functional-design.definitions"]);
        api.MapGet("/sessions/{id:guid}", async (Guid id, FunctionalDesignOperations design, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await design.Detail(id, ct)))).WithResource("functional-design.sessions", "show", "read");
        api.MapGet("/sessions/{id:guid}/markdown", async (Guid id, FunctionalDesignOperations design, CancellationToken ct) =>
            Results.Text(await design.Export(id, ct), "text/markdown; charset=utf-8")).WithResource("functional-design.sessions", "export", "read", [], format: "markdown", notes: "Exports versioned interview Markdown, not operational settings.");
        api.MapPost("/sessions/{id:guid}/answers", async (Guid id, SaveDesignAnswers request, FunctionalDesignOperations design, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await design.SaveAnswers(id, request, ct)))).WithResource("functional-design.sessions", "answer", "write");
        api.MapPost("/sessions/{id:guid}/import", async (Guid id, ImportDesignAnswers request, FunctionalDesignOperations design, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await design.Import(id, request, ct)))).WithResource("functional-design.sessions", "import", "write", [], format: "json", notes: "Imports Markdown answers inside a JSON request for explicit review; does not apply settings.");
        api.MapGet("/sessions/{id:guid}/plan", async (Guid id, FunctionalDesignOperations design, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await design.Preview(id, ct)))).WithProjection("functional-design.plan", "preview");
        api.MapPost("/sessions/{id:guid}/apply", async (Guid id, ApplyDesign request, FunctionalDesignOperations design, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await design.Apply(id, request, ct)))).WithResource("functional-design.evidence", "reviewed-apply", "write", ["functional-design.sessions", "configuration.entries"], notes: "Requires a fresh authorized review fingerprint; only supported executable bindings apply atomically.");
        return endpoints;
    }
}
