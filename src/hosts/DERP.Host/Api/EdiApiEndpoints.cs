using DERP.EdiIntegration;

namespace DERP.Web.Api;

public static class EdiApiEndpoints
{
    public sealed record ReceiveEdiRequest(byte[] Payload, string? OriginalFilename);
    public sealed record ResolvePartnerRequest(Guid PartnerId, bool Confirmed);

    public static IEndpointRouteBuilder MapEdiApi(this IEndpointRouteBuilder endpoints)
    {
        var api = endpoints.MapGroup("/api/oms/edi").WithTags("EDI receipt and inspection");
        api.AddEndpointFilter<OperationHttpFilter>();
        api.MapPost("/documents", async (ReceiveEdiRequest request, EdiDocumentOperations operations, CancellationToken ct) =>
        {
            var id = await operations.Receive(request.Payload, "api", request.OriginalFilename, ct);
            return Results.Created($"/api/oms/edi/documents/{id}", ApiDocument<object>.Create(new { id }));
        }).WithResource("edi.documents", "receive", "write");
        api.MapGet("/documents", async (string? direction, EdiDocumentOperations operations, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await operations.List(direction ?? "Inbound", ct: ct))))
            .WithResource("edi.documents", "list", "read");
        api.MapGet("/documents/{id:guid}", async (Guid id, EdiDocumentOperations operations, CancellationToken ct) =>
        {
            var detail = await operations.Get(id, ct);
            return detail is null ? Missing() : Results.Ok(ApiDocument<object>.Create(detail));
        }).WithResource("edi.documents", "show", "read");
        api.MapPost("/documents/{id:guid}/inspect", async (Guid id, EdiDocumentOperations operations, CancellationToken ct) =>
        {
            if (await operations.Get(id, ct) is null) return Missing();
            await operations.Inspect(id, ct);
            return Results.NoContent();
        }).WithResource("edi.documents", "inspect", "write");
        api.MapGet("/transactions/{id:guid}", async (Guid id, EdiDocumentOperations operations, CancellationToken ct) =>
        {
            var detail = await operations.GetTransaction(id, ct);
            return detail is null ? Missing() : Results.Ok(ApiDocument<object>.Create(detail));
        }).WithResource("edi.transactions", "show", "read");
        api.MapPost("/transactions/{id:guid}/preview", async (Guid id, EdiProcessingOperations operations, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await operations.Preview(id, ct))))
            .WithResource("edi.transactions", "preview", "write");
        api.MapPost("/transactions/{id:guid}/process", async (Guid id, EdiProcessingApproval approval,
            EdiProcessingOperations operations, DERP.Web.Operations.WebBusinessOperations business, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await operations.Process(await business.Sales(false, ct), id, approval, ct))))
            .WithResource("edi.transactions", "process", "write");
        api.MapPost("/transactions/{id:guid}/retry", async (Guid id, EdiProcessingApproval approval,
            EdiProcessingOperations operations, DERP.Web.Operations.WebBusinessOperations business, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await operations.Retry(await business.Sales(false, ct), id, approval, ct))))
            .WithResource("edi.transactions", "retry", "write");
        api.MapPost("/transactions/{id:guid}/resolve-partner", async (Guid id, ResolvePartnerRequest request, EdiProcessingOperations operations, CancellationToken ct) =>
        {
            await operations.ResolvePartner(id, request.PartnerId, request.Confirmed, ct); return Results.NoContent();
        }).WithResource("edi.transactions", "resolve-partner", "write");
        api.MapGet("/partners/{partnerId:guid}/item-references", async (Guid partnerId, PartnerReferenceOperations operations, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await operations.Items(partnerId, ct)))).WithResource("edi.partner-item-references", "list", "read");
        api.MapGet("/partners/{partnerId:guid}/item-references/{id:guid}", async (Guid partnerId, Guid id, PartnerReferenceOperations operations, CancellationToken ct) =>
        { var row = await operations.GetItem(partnerId, id, ct); return row is null ? Missing() : Results.Ok(ApiDocument<object>.Create(row)); })
            .WithResource("edi.partner-item-references", "show", "read");
        api.MapPut("/partners/{partnerId:guid}/item-references/{id:guid}", async (Guid partnerId, Guid id, SavePartnerItemReference request, PartnerReferenceOperations operations, CancellationToken ct) =>
        {
            if (request.PartnerId != partnerId || request.Id != id) throw new ArgumentException("Mapping identity must match the route.");
            return Results.Ok(ApiDocument<object>.Create(await operations.SaveItem(request, ct)));
        }).WithResource("edi.partner-item-references", "save", "write");
        api.MapGet("/partners/{partnerId:guid}/location-references", async (Guid partnerId, PartnerReferenceOperations operations, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await operations.Locations(partnerId, ct)))).WithResource("edi.partner-location-references", "list", "read");
        api.MapGet("/partners/{partnerId:guid}/location-references/{id:guid}", async (Guid partnerId, Guid id, PartnerReferenceOperations operations, CancellationToken ct) =>
        { var row = await operations.GetLocation(partnerId, id, ct); return row is null ? Missing() : Results.Ok(ApiDocument<object>.Create(row)); })
            .WithResource("edi.partner-location-references", "show", "read");
        api.MapPut("/partners/{partnerId:guid}/location-references/{id:guid}", async (Guid partnerId, Guid id, SavePartnerLocationReference request, PartnerReferenceOperations operations, CancellationToken ct) =>
        {
            if (request.PartnerId != partnerId || request.Id != id) throw new ArgumentException("Mapping identity must match the route.");
            return Results.Ok(ApiDocument<object>.Create(await operations.SaveLocation(request, ct)));
        }).WithResource("edi.partner-location-references", "save", "write");
        api.MapGet("/metrics", async (EdiWorkspaceOperations operations, CancellationToken ct) => Results.Ok(ApiDocument<object>.Create(await operations.Metrics(ct))))
            .WithResource("edi.transactions", "metrics", "read");
        api.MapGet("/attention", async (EdiWorkspaceOperations operations, CancellationToken ct) => Results.Ok(ApiDocument<object>.Create(await operations.Attention(ct))))
            .WithResource("edi.transactions", "attention", "read");
        api.MapGet("/activity", async (EdiWorkspaceOperations operations, CancellationToken ct) => Results.Ok(ApiDocument<object>.Create(await operations.Recent(ct))))
            .WithResource("edi.processing-attempts", "activity", "read");
        return endpoints;
    }

    private static IResult Missing() => Results.Problem(statusCode: 404, title: "EDI resource not found.",
        type: "urn:derp:problem:edi-resource-not-found", extensions: new Dictionary<string, object?> { ["code"] = "edi-resource-not-found" });
}
