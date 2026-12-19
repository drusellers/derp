using DERP.Web.Operations;
using DERP.OrderToCash;
using DERP.ProcureToPay;
using DERP.Web.Processes;

namespace DERP.Web.Api;

public static class OrderApprovalApiEndpoints
{
    public sealed record SubmitRequest(Guid CommandId, Guid ExpectedVersion);
    public sealed record ReviewRequest(Guid CommandId, Guid ExpectedVersion, Guid SubmissionId, string? Reason);
    public sealed record SalesDraftRequest(Guid CommandId, Guid ExpectedVersion, DateOnly Date, string? CustomerReference, IReadOnlyList<SalesDraftLine> Lines);
    public sealed record PurchaseDraftRequest(Guid CommandId, Guid ExpectedVersion, DateOnly Date, IReadOnlyList<PurchaseDraftLine> Lines);

    public static IEndpointRouteBuilder MapOrderApprovalApi(this IEndpointRouteBuilder endpoints)
    {
        var api = endpoints.MapGroup("/api").WithTags("Order approval");
        api.AddEndpointFilter<OperationHttpFilter>();
        api.MapPost("/oms/sales/orders/{orderId:guid}/submit", async (Guid orderId, SubmitRequest r, WebBusinessOperations p, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await (await p.Sales(false, ct)).SubmitOrder(r.CommandId, orderId, r.ExpectedVersion, ct)))).WithResource("sales.orders", "submit", "write")
            .WithMetadata(new DERP.Abstractions.Modules.ModuleOperationAdapterMetadata("DERP.SalesOperations", DERP.ModuleDeclarations.SalesOperationsPublicSurface.SubmitOrderWithVersionId));
        api.MapPost("/pms/purchasing/orders/{orderId:guid}/submit", async (Guid orderId, SubmitRequest r, WebBusinessOperations p, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await (await p.Purchasing(false, ct)).SubmitPurchaseOrder(r.CommandId, orderId, r.ExpectedVersion, ct)))).WithResource("purchasing.orders", "submit", "write");
        foreach (var action in new[] { "approve", "return", "withdraw" })
        {
            api.MapPost("/oms/sales/orders/{orderId:guid}/" + action, async (Guid orderId, ReviewRequest r, WebBusinessOperations p, CancellationToken ct) =>
            {
                var workflow = await p.Sales(false, ct);
                var result = action switch
                {
                    "approve" => await workflow.ApproveOrder(r.CommandId, orderId, r.ExpectedVersion, r.SubmissionId, ct),
                    "return" => await workflow.ReturnOrder(r.CommandId, orderId, r.ExpectedVersion, r.SubmissionId, r.Reason ?? "", ct),
                    _ => await workflow.WithdrawOrder(r.CommandId, orderId, r.ExpectedVersion, r.SubmissionId, ct)
                };
                return Results.Ok(ApiDocument<object>.Create(result));
            }).WithResource("sales.orders", action, "write");
            api.MapPost("/pms/purchasing/orders/{orderId:guid}/" + action, async (Guid orderId, ReviewRequest r, WebBusinessOperations p, CancellationToken ct) =>
            {
                var workflow = await p.Purchasing(false, ct);
                var result = action switch
                {
                    "approve" => await workflow.ApprovePurchaseOrder(r.CommandId, orderId, r.ExpectedVersion, r.SubmissionId, ct),
                    "return" => await workflow.ReturnPurchaseOrder(r.CommandId, orderId, r.ExpectedVersion, r.SubmissionId, r.Reason ?? "", ct),
                    _ => await workflow.WithdrawPurchaseOrder(r.CommandId, orderId, r.ExpectedVersion, r.SubmissionId, ct)
                };
                return Results.Ok(ApiDocument<object>.Create(result));
            }).WithResource("purchasing.orders", action, "write");
        }
        api.MapGet("/oms/sales/orders/{orderId:guid}/actions", async (Guid orderId, WebBusinessOperations p, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await (await p.Sales(false, ct)).OrderActions(orderId, ct)))).WithProjection("sales.order-preview", "actions");
        api.MapGet("/pms/purchasing/orders/{orderId:guid}/actions", async (Guid orderId, WebBusinessOperations p, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await (await p.Purchasing(false, ct)).OrderActions(orderId, ct)))).WithProjection("purchasing.order-preview", "actions");
        api.MapGet("/oms/sales/orders/{orderId:guid}/history", async (Guid orderId, WebBusinessOperations p, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await (await p.Sales(false, ct)).OrderHistory(orderId, ct)))).WithResource("sales.orders", "history", "read");
        api.MapGet("/pms/purchasing/orders/{orderId:guid}/history", async (Guid orderId, WebBusinessOperations p, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await (await p.Purchasing(false, ct)).OrderHistory(orderId, ct)))).WithResource("purchasing.orders", "history", "read");
        api.MapPut("/oms/sales/orders/{orderId:guid}/draft", async (Guid orderId, SalesDraftRequest r, WebBusinessOperations p, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await (await p.Sales(false, ct)).SaveOrderDraft(r.CommandId, orderId, r.ExpectedVersion, r.Date, r.CustomerReference, r.Lines, ct)))).WithResource("sales.orders", "save-draft", "write", ["inventory.items"]);
        api.MapPut("/pms/purchasing/orders/{orderId:guid}/draft", async (Guid orderId, PurchaseDraftRequest r, WebBusinessOperations p, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await (await p.Purchasing(false, ct)).SavePurchaseOrderDraft(r.CommandId, orderId, r.ExpectedVersion, r.Date, r.Lines, ct)))).WithResource("purchasing.orders", "save-draft", "write", ["inventory.items"]);
        return endpoints;
    }
}
