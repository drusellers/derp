using DERP.Web.Operations;
using DERP.Abstractions;
using DERP.OrderToCash;
using DERP.ProcureToPay;
using DERP.Stock;
using DERP.Warehouse;
using DERP.Web.Processes;
using Microsoft.EntityFrameworkCore;

namespace DERP.Web.Api;

/// <summary>Explicit authorized warehouse commands. Posted stock and allocation history are never exposed as CRUD.</summary>
public static class WarehouseApiEndpoints
{
    public sealed record AllocationRequest(Guid CommandId, IReadOnlyList<ShippingSelection> Lines);
    public sealed record ReleaseRequest(Guid CommandId, IReadOnlyList<AllocationRelease> Releases, string Reason);
    public sealed record ShipmentRequest(Guid CommandId, DateOnly Date, IReadOnlyList<ShippingSelection> Lines, string? FreightProvider = null);
    public sealed record ReceiptRequest(Guid CommandId, DateOnly Date, IReadOnlyList<ReceivingSelection> Lines);
    public sealed record BinRequest(Guid ExpectedWarehouseVersion, string Code, string Name);
    public sealed record BinEditRequest(Guid ExpectedWarehouseVersion, Guid ExpectedVersion, string Code, string Name, bool IsActive);
    public sealed record DefaultBinRequest(Guid ExpectedWarehouseVersion, Guid BinId);

    public static IEndpointRouteBuilder MapWarehouseApi(this IEndpointRouteBuilder endpoints)
    {
        var api = endpoints.MapGroup("/api").WithTags("Warehouse");
        api.AddEndpointFilter<OperationHttpFilter>();
        api.MapGet("/wms/sales/orders/{orderId:guid}/allocations", async (Guid orderId, WebBusinessOperations p, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await (await p.Sales(false, ct)).OrderAllocations(orderId, ct)))).WithResource("warehouse.allocations", "list", "read");
        api.MapPost("/wms/sales/orders/{orderId:guid}/allocations", async (Guid orderId, AllocationRequest r, WebBusinessOperations p, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await (await p.Sales(false, ct)).AllocateOrderStock(r.CommandId, orderId, r.Lines, ct)))).WithResource("warehouse.allocations", "allocate", "write", ["sales.orders", "warehouse.bins", "stock.movements"]);
        api.MapPost("/wms/sales/orders/{orderId:guid}/allocations/preview", async (Guid orderId, AllocationRequest r, WebBusinessOperations p, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await (await p.Sales(false, ct)).ExplainAllocation(orderId, r.Lines, ct)))).WithProjection("warehouse.allocation-preview", "preview");
        api.MapPost("/wms/sales/orders/{orderId:guid}/allocations/release", async (Guid orderId, ReleaseRequest r, WebBusinessOperations p, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await (await p.Sales(false, ct)).ReleaseOrderStock(r.CommandId, orderId, r.Releases, r.Reason, ct)))).WithResource("warehouse.allocations", "release", "write", ["sales.orders"]);
        api.MapPost("/oms/sales/orders/{orderId:guid}/shipments", async (Guid orderId, ShipmentRequest r, WebBusinessOperations p, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await (await p.Sales(false, ct)).ShipOrder(r.CommandId, orderId, r.Date, r.Lines, ct, r.FreightProvider)))).WithResource("sales.shipments", "ship", "write", ["sales.orders", "warehouse.allocations", "stock.movements"]);
        api.MapPost("/oms/sales/orders/{orderId:guid}/shipments/preview", async (Guid orderId, ShipmentRequest r, WebBusinessOperations p, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await (await p.Sales(false, ct)).ExplainShipment(orderId, r.Date, r.Lines, ct)))).WithProjection("sales.shipment-preview", "preview");
        api.MapPost("/oms/sales/orders/{orderId:guid}/shipments/allocate-and-ship", async (Guid orderId, ShipmentRequest r, WebBusinessOperations p, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await (await p.Sales(false, ct)).AllocateAndShipOrder(r.CommandId, orderId, r.Date, r.Lines, ct, r.FreightProvider)))).WithResource("sales.shipments", "allocate-and-ship", "write", ["sales.orders", "warehouse.allocations", "stock.movements"]);
        api.MapPost("/oms/sales/orders/{orderId:guid}/shipments/allocate-and-ship/preview", async (Guid orderId, ShipmentRequest r, WebBusinessOperations p, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await (await p.Sales(false, ct)).ExplainAllocateAndShip(orderId, r.Date, r.Lines, ct)))).WithProjection("sales.shipment-preview", "allocate-and-ship-preview");
        api.MapPost("/pms/purchasing/orders/{orderId:guid}/receipts", async (Guid orderId, ReceiptRequest r, WebBusinessOperations p, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await (await p.Purchasing(true, ct)).ReceivePurchaseOrder(r.CommandId, orderId, r.Date, r.Lines, ct)))).WithResource("purchasing.receipts", "receive", "write", ["purchasing.orders", "warehouse.bins", "stock.movements", "gl.journals"]);
        api.MapPost("/pms/purchasing/orders/{orderId:guid}/receipts/preview", async (Guid orderId, ReceiptRequest r, WebBusinessOperations p, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await (await p.Purchasing(true, ct)).ExplainReceiving(orderId, r.Date, r.Lines, ct)))).WithProjection("purchasing.receipt-preview", "preview");
        api.MapGet("/wms/stock/on-hand", async (Guid itemId, Guid binId, StockOperations stock, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await stock.Availability(itemId, binId, ct)))).WithProjection("stock.on-hand", "inspect");
        api.MapPost("/wms/stock/post", async (StockRequest r, StockOperations stock, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await stock.Post(r, ct)))).WithResource("stock.movements", "post", "write", ["inventory.items", "warehouse.bins", "warehouse.allocations"]);
        api.MapGet("/wms/warehouse/warehouses/{warehouseId:guid}/bins", async (Guid warehouseId, int? limit,
            WarehouseDbContext db, IOperationAuthorizer authorizer, CancellationToken ct) =>
        {
            if (limit is < 1 or > 1000) throw new ArgumentException("Limit must be 1–1000.");
            await Require(authorizer, "ReadWarehouse", warehouseId, ct);
            var bins = await db.Bins.AsNoTracking().Where(b => b.WarehouseId == warehouseId).OrderBy(b => b.Code).Take(limit ?? 100).ToListAsync(ct);
            foreach (var bin in bins) await Require(authorizer, "ReadWarehouse", bin.Id, ct);
            return Results.Ok(ApiDocument<object>.Create(bins));
        }).WithResource("warehouse.bins", "list", "read");
        api.MapPost("/wms/warehouse/warehouses/{warehouseId:guid}/bins", async (Guid warehouseId, BinRequest r, WarehouseOperations operations, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await operations.AddBin(warehouseId, r.ExpectedWarehouseVersion, r.Code, r.Name, ct)))).WithResource("warehouse.bins", "create", "write", ["warehouse.warehouses"]);
        api.MapPut("/wms/warehouse/warehouses/{warehouseId:guid}/default-bin", async (Guid warehouseId, DefaultBinRequest r, WarehouseOperations operations, CancellationToken ct) =>
        {
            await operations.ChangeDefaultBin(warehouseId, r.ExpectedWarehouseVersion, r.BinId, ct);
            return Results.Ok(ApiDocument<object>.Create(new { warehouseId, r.BinId }));
        }).WithResource("warehouse.warehouses", "set-default-bin", "write", ["warehouse.bins"]);
        api.MapPut("/wms/warehouse/bins/{binId:guid}", async (Guid binId, BinEditRequest r, WarehouseDbContext db,
            WarehouseOperations operations, IOperationAuthorizer authorizer, CancellationToken ct) =>
        {
            await Require(authorizer, "MaintainWarehouse", binId, ct);
            var warehouseId = await db.Bins.Where(b => b.Id == binId).Select(b => (Guid?)b.WarehouseId).SingleOrDefaultAsync(ct)
                ?? throw new KeyNotFoundException("Bin not found.");
            await operations.EditBin(warehouseId, r.ExpectedWarehouseVersion, binId, r.ExpectedVersion, r.Code, r.Name, r.IsActive, ct);
            return Results.Ok(ApiDocument<object>.Create(new { binId }));
        }).WithResource("warehouse.bins", "update", "write", ["warehouse.warehouses"]);
        return endpoints;
    }

    private static async Task Require(IOperationAuthorizer authorizer, string operation, Guid id, CancellationToken ct)
    {
        if (!await authorizer.IsAllowed(operation, id, ct)) throw new UnauthorizedAccessException();
    }
}
