using DERP.Web.Operations;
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
        string? ServiceId, DateOnly PlannedShipDate, string? CarrierId = null, string? ShipViaId = null);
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
        }).WithResource("sales.freight-settings", "services", "read");
        api.MapGet("/sales/freight/ship-vias", async (IConfiguration configuration, DERP.Abstractions.IOperationAuthorizer authorizer, CancellationToken ct) =>
        {
            if (!await authorizer.IsAllowed("ReadConfiguration", Guid.Empty, ct)) throw new UnauthorizedAccessException("Ship Via access denied.");
            return Results.Ok(ApiDocument<object>.Create(DERP.OrderToCash.ShipViaCatalog.Parse(configuration[DERP.OrderToCash.ShipViaCatalog.Key]).Where(p => p.IsActive)));
        }).WithResource("sales.ship-via", "list", "read");
        api.MapGet("/mdm/customers/{customerId:guid}/addresses", async (Guid customerId, CustomerAddressOperations addresses, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await addresses.List(customerId, ct)))).WithResource("customers.addresses", "list", "read");
        api.MapPut("/mdm/customers/{customerId:guid}/ship-tos/{id:guid}", async (Guid customerId, Guid id, SaveCustomerAddress request, CustomerAddressOperations addresses, CancellationToken ct) =>
        {
            if (request.Id != id) throw new ArgumentException("Address identity must match the route.");
            return Results.Ok(ApiDocument<object>.Create(await addresses.Save(customerId, true, request, ct)));
        }).WithResource("customers.addresses", "save-ship-to", "write", ["customers.customers"]);
        api.MapPut("/mdm/customers/{customerId:guid}/bill-tos/{id:guid}", async (Guid customerId, Guid id, SaveCustomerAddress request, CustomerAddressOperations addresses, CancellationToken ct) =>
        {
            if (request.Id != id) throw new ArgumentException("Address identity must match the route.");
            return Results.Ok(ApiDocument<object>.Create(await addresses.Save(customerId, false, request, ct)));
        }).WithResource("customers.addresses", "save-bill-to", "write", ["customers.customers"]);
        api.MapPost("/oms/sales/orders/{orderId:guid}/delivery", async (Guid orderId, DeliveryRequest request, WebBusinessOperations processes, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await (await processes.Sales(false, ct)).SetOrderDelivery(request.CommandId, orderId, request.ShipToId, request.BillToId, request.ShippingAmount, ct)))).WithResource("sales.orders", "set-delivery", "write", ["customers.addresses"]);
        api.MapPost("/oms/sales/orders/{orderId:guid}/freight/quote", async (Guid orderId, FreightRequest request, WebBusinessOperations processes, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await (await processes.Sales(false, ct)).QuoteOrderFreight(request.CommandId, orderId,
                request.OriginWarehouseId, request.ShipToId, request.BillToId, request.ServiceId ?? "", request.PlannedShipDate, ct, request.CarrierId, request.ShipViaId)))).WithResource("sales.freight-calculations", "quote", "write", ["sales.orders", "sales.freight-settings", "sales.ship-via", "warehouse.warehouses", "customers.addresses"]);
        api.MapGet("/oms/sales/orders/{orderId:guid}/freight", async (Guid orderId, WebBusinessOperations processes, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await (await processes.Sales(false, ct)).FreightHistory(orderId, ct)))).WithResource("sales.freight-calculations", "history", "read");
        api.MapPost("/oms/sales/orders/{orderId:guid}/tax/calculate", async (Guid orderId, TaxRequest request, WebBusinessOperations processes, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await (await processes.Sales(false, ct)).CalculateOrderTax(request.CommandId, orderId, ct)))).WithResource("sales.tax-calculations", "calculate", "write", ["sales.orders", "sales.tax-settings"]);
        api.MapGet("/oms/sales/orders/{orderId:guid}/tax", async (Guid orderId, WebBusinessOperations processes, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await (await processes.Sales(false, ct)).TaxHistory(orderId, ct)))).WithResource("sales.tax-calculations", "history", "read");
        return endpoints;
    }
}
