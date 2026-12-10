using DERP.Planning;

namespace DERP.Web.Api;

public static class PurchaseProposalApiEndpoints
{
    public static IEndpointRouteBuilder MapPurchaseProposalApi(this IEndpointRouteBuilder endpoints)
    {
        var api = endpoints.MapGroup("/api/ims/planning/proposals").WithTags("Purchase proposals");
        api.AddEndpointFilter<OperationHttpFilter>();
        api.MapGet("/", async (Guid itemId, Guid warehouseId, bool? includeSuperseded, int? limit, int? offset,
            PurchaseProposalOperations proposals, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await proposals.List(itemId, warehouseId, includeSuperseded ?? false, limit ?? 100, offset ?? 0, ct)))).WithResource("planning.proposals", "list", "read");
        api.MapGet("/preview", async (Guid itemId, Guid warehouseId, DateOnly planningDate,
            PurchaseProposalOperations proposals, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await proposals.Preview(itemId, warehouseId, planningDate, ct)))).WithProjection("planning.proposal-preview", "preview");
        api.MapGet("/{id:guid}", async (Guid id, PurchaseProposalOperations proposals, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await proposals.Detail(id, ct)))).WithResource("planning.proposals", "show", "read");
        api.MapGet("/graphs/{operation}", (string operation, int? version) =>
            Results.Ok(ApiDocument<object>.Create(PurchaseProposalOperations.Graph(operation, version ?? 1)))).WithResource("planning.proposals", "graphs", "read");
        api.MapPost("/refresh/bulk/preview", async (ProposalRefresh[] requests, BulkProposalRefresh bulk, CancellationToken ct) =>
            Results.Ok(ApiDocument<BulkRefreshResult>.Create(await bulk.Run(requests, true, ct)))).WithProjection("planning.proposal-preview", "bulk-refresh-preview");
        api.MapPost("/refresh/bulk", async (ProposalRefresh[] requests, BulkProposalRefresh bulk, CancellationToken ct) =>
            Results.Ok(ApiDocument<BulkRefreshResult>.Create(await bulk.Run(requests, false, ct)))).WithResource("planning.proposals", "bulk-refresh", "write", ["sales.orders", "purchasing.orders", "inventory.items", "warehouse.warehouses"]);
        api.MapPost("/refresh/preview", async (ProposalRefresh request, PurchaseProposalOperations proposals, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await proposals.ExplainRefresh(request, ct)))).WithProjection("planning.proposal-preview", "refresh-preview");
        api.MapPost("/refresh", async (ProposalRefresh request, PurchaseProposalOperations proposals, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await proposals.Refresh(request, ct)))).WithResource("planning.proposals", "refresh", "write", ["sales.orders", "purchasing.orders", "inventory.items", "warehouse.warehouses"]);
        api.MapPost("/convert/preview", async (ProposalConversion request, PurchaseProposalOperations proposals, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await proposals.ExplainConversion(request, ct)))).WithProjection("planning.proposal-preview", "convert-preview");
        api.MapPost("/convert", async (ProposalConversion request, PurchaseProposalOperations proposals, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await proposals.Convert(request, ct)))).WithResource("planning.proposals", "convert", "write", ["purchasing.orders", "purchasing.supplier-items", "vendors.vendors"]);
        return endpoints;
    }
}
