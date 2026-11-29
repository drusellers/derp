using DERP.Customers;
using DERP.Web.Processes;

namespace DERP.Web.Api;

public static class SalesTaxApiEndpoints
{
    public sealed record DeliveryRequest(Guid CommandId, Guid ShipToId, Guid? BillToId,
        [property: System.Text.Json.Serialization.JsonRequired] decimal ShippingAmount);
    public sealed record TaxRequest(Guid CommandId);
    [System.Text.Json.Serialization.JsonUnmappedMemberHandling(System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow)]
    public sealed record FreightRequest(Guid CommandId, Guid OriginWarehouseId, Guid ShipToId, Guid? BillToId,
        string ServiceId, DateOnly PlannedShipDate, string? CarrierId = null);
    public static IEndpointRouteBuilder MapSalesTaxApi(this IEndpointRouteBuilder endpoints)
    {
        var api = endpoints.MapGroup("/api").WithTags("Sales tax and addresses");
        api.AddEndpointFilter<OperationHttpFilter>();
        api.AddEndpointFilter(async (context, next) =>
        {
            try { return await next(context); }
            catch (DERP.Tax.TaxProviderException) { return Results.Problem(statusCode: 502, title: "Tax provider failed; no new calculation was applied."); }
        });
        api.MapGet("/sales/freight/services", async (IConfiguration configuration, DERP.Abstractions.IOperationAuthorizer authorizer, CancellationToken ct) =>
        {
            if (!await authorizer.IsAllowed("ReadConfiguration", Guid.Empty, ct)) throw new UnauthorizedAccessException("Freight catalog access denied.");
            return Results.Ok(ApiDocument<object>.Create(DERP.OrderToCash.FreightCatalog.Services(
                DERP.OrderToCash.FreightCatalog.Parse(configuration[DERP.OrderToCash.FreightCatalog.Key]))));
        });
        api.MapGet("/customers/{customerId:guid}/addresses", async (Guid customerId, CustomerAddressOperations addresses, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await addresses.List(customerId, ct))));
        api.MapPut("/customers/{customerId:guid}/ship-tos/{id:guid}", async (Guid customerId, Guid id, SaveCustomerAddress request, CustomerAddressOperations addresses, CancellationToken ct) =>
        {
            if (request.Id != id) throw new ArgumentException("Address identity must match the route.");
            return Results.Ok(ApiDocument<object>.Create(await addresses.Save(customerId, true, request, ct)));
        });
        api.MapPut("/customers/{customerId:guid}/bill-tos/{id:guid}", async (Guid customerId, Guid id, SaveCustomerAddress request, CustomerAddressOperations addresses, CancellationToken ct) =>
        {
            if (request.Id != id) throw new ArgumentException("Address identity must match the route.");
            return Results.Ok(ApiDocument<object>.Create(await addresses.Save(customerId, false, request, ct)));
        });
        api.MapPost("/sales/orders/{orderId:guid}/delivery", async (Guid orderId, DeliveryRequest request, WebProcesses processes, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await (await processes.Sales(false, ct)).SetOrderDelivery(request.CommandId, orderId, request.ShipToId, request.BillToId, request.ShippingAmount, ct))));
        api.MapPost("/sales/orders/{orderId:guid}/freight/quote", async (Guid orderId, FreightRequest request, WebProcesses processes, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await (await processes.Sales(false, ct)).QuoteOrderFreight(request.CommandId, orderId,
                request.OriginWarehouseId, request.ShipToId, request.BillToId, request.ServiceId, request.PlannedShipDate, ct, request.CarrierId))));
        api.MapGet("/sales/orders/{orderId:guid}/freight", async (Guid orderId, WebProcesses processes, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await (await processes.Sales(false, ct)).FreightHistory(orderId, ct))));
        api.MapPost("/sales/orders/{orderId:guid}/tax/calculate", async (Guid orderId, TaxRequest request, WebProcesses processes, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await (await processes.Sales(false, ct)).CalculateOrderTax(request.CommandId, orderId, ct))));
        api.MapGet("/sales/orders/{orderId:guid}/tax", async (Guid orderId, WebProcesses processes, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await (await processes.Sales(false, ct)).TaxHistory(orderId, ct))));
        return endpoints;
    }
}
