using DERP.Planning;

namespace DERP.Web.Api;

public static class PurchaseProposalApiEndpoints
{
    public static IEndpointRouteBuilder MapPurchaseProposalApi(this IEndpointRouteBuilder endpoints)
    {
        var api = endpoints.MapGroup("/api/planning/proposals").WithTags("Purchase proposals");
        api.AddEndpointFilter<OperationHttpFilter>();
        api.MapGet("/", async (Guid itemId, Guid warehouseId, bool? includeSuperseded, int? limit, int? offset,
            PurchaseProposalOperations proposals, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await proposals.List(itemId, warehouseId, includeSuperseded ?? false, limit ?? 100, offset ?? 0, ct))));
        api.MapGet("/preview", async (Guid itemId, Guid warehouseId, DateOnly planningDate,
            PurchaseProposalOperations proposals, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await proposals.Preview(itemId, warehouseId, planningDate, ct))));
        api.MapGet("/{id:guid}", async (Guid id, PurchaseProposalOperations proposals, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await proposals.Detail(id, ct))));
        api.MapGet("/graphs/{operation}", (string operation, int? version) =>
            Results.Ok(ApiDocument<object>.Create(PurchaseProposalOperations.Graph(operation, version ?? 1))));
        api.MapPost("/refresh/bulk/preview", async (ProposalRefresh[] requests, BulkProposalRefresh bulk, CancellationToken ct) =>
            Results.Ok(ApiDocument<BulkRefreshResult>.Create(await bulk.Run(requests, true, ct))));
        api.MapPost("/refresh/bulk", async (ProposalRefresh[] requests, BulkProposalRefresh bulk, CancellationToken ct) =>
            Results.Ok(ApiDocument<BulkRefreshResult>.Create(await bulk.Run(requests, false, ct))));
        api.MapPost("/refresh/preview", async (ProposalRefresh request, PurchaseProposalOperations proposals, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await proposals.ExplainRefresh(request, ct))));
        api.MapPost("/refresh", async (ProposalRefresh request, PurchaseProposalOperations proposals, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await proposals.Refresh(request, ct))));
        api.MapPost("/convert/preview", async (ProposalConversion request, PurchaseProposalOperations proposals, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await proposals.ExplainConversion(request, ct))));
        api.MapPost("/convert", async (ProposalConversion request, PurchaseProposalOperations proposals, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await proposals.Convert(request, ct))));
        return endpoints;
    }
}
