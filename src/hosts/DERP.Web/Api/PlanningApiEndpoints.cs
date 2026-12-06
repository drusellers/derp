using DERP.Web.Operations;
using DERP.Abstractions;
using DERP.Planning;
using DERP.Web.Processes;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DERP.Web.Api;

/// <summary>Explicit operation endpoints, never entity CRUD. Local dev/test authorization only.</summary>
public static class PlanningApiEndpoints
{
    public sealed record ScheduleRequest(Guid CommandId, Guid WarehouseId, DateOnly ExpectedDate);
    public sealed record SupplierRequest(
        [property: System.Text.Json.Serialization.JsonRequired] int LeadTimeDays,
        [property: System.Text.Json.Serialization.JsonRequired] decimal UnitPrice,
        [property: System.Text.Json.Serialization.JsonRequired] string VendorItemNumber,
        [property: System.Text.Json.Serialization.JsonRequired] bool IsPreferred,
        [property: System.Text.Json.Serialization.JsonRequired] Guid ExpectedVersion);

    public static IEndpointRouteBuilder MapPlanningApi(this IEndpointRouteBuilder endpoints)
    {
        var api = endpoints.MapGroup("/api").WithTags("Planning and purchasing");
        api.AddEndpointFilter<OperationHttpFilter>();
        api.MapGet("/antiforgery", (HttpContext context, IAntiforgery antiforgery) =>
        {
            var tokens = antiforgery.GetAndStoreTokens(context);
            context.Response.Headers.CacheControl = "no-store";
            return Results.Ok(ApiDocument<object>.Create(new { tokens.RequestToken, headerName = "X-CSRF-TOKEN" }));
        }).AsPlatformEndpoint("Browser antiforgery token exchange, not business data.");
        api.MapGet("/ims/planning/inventory", async (Guid? itemId, Guid? warehouseId, DateOnly planningDate,
            bool? exceptionsOnly, bool? showAll, int? limit, int? offset, int? unassignedOffset,
            InventoryPlanningInquiry inquiry, CancellationToken ct) =>
            Results.Ok(ApiDocument<InventoryPlanningResult>.Create(await inquiry.Read(
                new(itemId, warehouseId, planningDate, exceptionsOnly ?? false, showAll ?? false, limit ?? 50, offset ?? 0, unassignedOffset ?? 0), ct)))).WithProjection("planning.inventory", "inspect");
        api.MapGet("/ims/planning/shortages", async (Guid itemId, Guid warehouseId, DateOnly planningDate,
            PlanningOperations planning, CancellationToken ct) =>
            Results.Ok(ApiDocument<ShortagePreview>.Create(await planning.PreviewShortages(itemId, warehouseId, planningDate, ct)))).WithProjection("planning.shortages", "inspect");
        api.MapGet("/pms/purchasing/supplier-items", async (Guid itemId, int? limit, int? offset, WebBusinessOperations processes, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await (await processes.Purchasing(false, ct))
                .SupplierItems(itemId, limit ?? 100, offset ?? 0, ct)))).WithResource("purchasing.supplier-items", "list", "read");
        api.MapPut("/pms/purchasing/supplier-items/{vendorId:guid}/{itemId:guid}", async (Guid vendorId, Guid itemId,
            SupplierRequest request, WebBusinessOperations processes, CancellationToken ct) =>
        {
            RequireId(vendorId); RequireId(itemId);
            if (request.LeadTimeDays is < 0 or > 3650) throw new ArgumentException("Lead time must be 0–3650 calendar days.");
            return Results.Ok(ApiDocument<object>.Create(await (await processes.Purchasing(false, ct))
                .SetSupplierItem(vendorId, itemId, request.LeadTimeDays, request.UnitPrice, request.VendorItemNumber,
                    request.IsPreferred, request.ExpectedVersion, ct)));
        }).WithResource("purchasing.supplier-items", "set", "write", ["vendors.vendors", "inventory.items"]);
        api.MapPost("/pms/purchasing/orders/{orderId:guid}/lines/{lineId:guid}/schedule/preview",
            async (Guid orderId, Guid lineId, ScheduleRequest request, WebBusinessOperations processes, CancellationToken ct) =>
        {
            ValidateSchedule(orderId, lineId, request);
            return Results.Ok(ApiDocument<OperationPreview>.Create(await (await processes.Purchasing(false, ct))
                .ExplainPurchaseOrderLineSchedule(orderId, lineId, request.WarehouseId, request.ExpectedDate, ct)));
        }).WithProjection("purchasing.schedule-preview", "preview");
        api.MapPost("/pms/purchasing/orders/{orderId:guid}/lines/{lineId:guid}/schedule",
            async (Guid orderId, Guid lineId, ScheduleRequest request, WebBusinessOperations processes, CancellationToken ct) =>
        {
            ValidateSchedule(orderId, lineId, request); RequireId(request.CommandId);
            return Results.Ok(ApiDocument<object>.Create(await (await processes.Purchasing(false, ct))
                .SchedulePurchaseOrderLine(request.CommandId, orderId, lineId, request.WarehouseId, request.ExpectedDate, ct)));
        }).WithResource("purchasing.schedules", "schedule", "write", ["purchasing.orders", "warehouse.warehouses"]);
        return endpoints;
    }

    private static void RequireId(Guid id)
    {
        if (id == Guid.Empty) throw new ArgumentException("Nonempty UUIDs are required.");
    }
    private static void ValidateSchedule(Guid order, Guid line, ScheduleRequest request)
    {
        RequireId(order); RequireId(line); RequireId(request.WarehouseId);
        if (request.ExpectedDate == default) throw new ArgumentException("An expected date is required.");
    }
}

/// <summary>Shared HTTP operation translation. Unexpected/infrastructure failures remain 500s.</summary>
public sealed class OperationHttpFilter(IAntiforgery antiforgery) : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        context.HttpContext.Response.Headers.CacheControl = "no-store";
        try
        {
            if (!HttpMethods.IsGet(context.HttpContext.Request.Method))
                await antiforgery.ValidateRequestAsync(context.HttpContext);
            return await next(context);
        }
        catch (AntiforgeryValidationException) { return Results.Problem(statusCode: 400, title: "A valid antiforgery token is required."); }
        catch (BulkRefreshInterruptedException ex)
        {
            return Results.Json(new { title = ex.Message, status = 500, partial = ex.Partial },
                statusCode: 500, contentType: "application/problem+json");
        }
        catch (DERP.Stock.StockBlockedException ex)
        {
            return Results.Json(new { title = "Stock posting blocked.", status = 409, evaluation = ex.Evaluation },
                statusCode: 409, contentType: "application/problem+json");
        }
        catch (OperationBlockedException ex)
        {
            return Results.Json(new { title = "Operation blocked.", status = 409, evaluation = ex.Evaluation },
                statusCode: 409, contentType: "application/problem+json");
        }
        catch (UnauthorizedAccessException) { return Results.Problem(statusCode: 403, title: "Operation access denied."); }
        catch (KeyNotFoundException) { return Results.Problem(statusCode: 404, title: "Resource was not found."); }
        catch (ArgumentException ex) { return Results.Problem(statusCode: 400, title: ex.Message); }
        catch (DbUpdateConcurrencyException) { return Results.Problem(statusCode: 409, title: "Resource changed; reload before retrying."); }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: "23505" or "23503" or "23514" })
        { return Results.Problem(statusCode: 409, title: "A database constraint rejected this operation."); }
        catch (InvalidOperationException ex) { return Results.Problem(statusCode: 409, title: ex.Message); }
    }
}
