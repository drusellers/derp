using DERP.Web.Operations;
using DERP.WarehouseManagement;
using DERP.Web.Processes;

namespace DERP.Web.Api;

public static class WarehouseExecutionApiEndpoints
{
    public sealed record CreateRequest(Guid CommandId, Guid ShipmentId, Guid OrderId, Guid WarehouseId,
        IReadOnlyList<WorkAllocation> Allocations, bool Picking, bool Packing, Guid? StagingBinId);
    public sealed record CommandRequest(Guid CommandId, Guid ExpectedVersion);
    public sealed record AssignRequest(Guid CommandId, Guid ExpectedVersion, string Worker);
    public sealed record ConfirmRequest(Guid CommandId, Guid ExpectedVersion, Guid LineId, Guid GrantId,
        PickConfirmationKind Kind, decimal Quantity, DateOnly Date, string Reason);
    public sealed record CartonRequest(Guid CommandId, Guid ExpectedVersion, Guid CartonId, string Label);
    public sealed record PackRequest(Guid CommandId, Guid ExpectedVersion, Guid CartonId, Guid LineId, decimal Quantity);
    public sealed record CloseRequest(Guid CommandId, Guid ExpectedVersion, Guid CartonId, bool Closed);
    public sealed record CancelRequest(Guid CommandId, Guid ExpectedVersion, string Reason);
    public sealed record DispatchRequest(Guid CommandId, Guid ExpectedVersion, DateOnly Date, string? FreightProvider);
    public sealed record PolicyRequest(Guid CommandId, Guid ExpectedVersion, bool RequirePicking, bool RequirePacking);

    public static IEndpointRouteBuilder MapWarehouseExecutionApi(this IEndpointRouteBuilder endpoints)
    {
        var api = endpoints.MapGroup("/api/wms/warehouse").WithTags("Warehouse execution");
        api.AddEndpointFilter<OperationHttpFilter>();
        api.MapGet("/work", async (Guid warehouseId, string? worker, int? limit, WebBusinessOperations p, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await (await p.Warehouse(ct)).WorkQueue(warehouseId, worker, limit ?? 100, ct)))).WithProjection("wms.work", "list");
        api.MapGet("/outbound/{id:guid}", async (Guid id, WebBusinessOperations p, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await (await p.Warehouse(ct)).Inspect(id, ct)))).WithResource("wms.outbound", "inspect", "read", ["wms.picking", "wms.cartons", "warehouse.allocations"]);
        api.MapPost("/outbound", async (CreateRequest r, WebBusinessOperations p, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await (await p.Warehouse(ct)).Create(r.CommandId, r.ShipmentId, r.OrderId, r.WarehouseId,
                r.Allocations, r.Picking, r.Packing, r.StagingBinId, ct)))).WithResource("wms.outbound", "outbound", "write", ["warehouse.allocations", "stock.movements", "wms.picking", "wms.cartons"]);
        api.MapPost("/outbound/{id:guid}/release", async (Guid id, CommandRequest r, WebBusinessOperations p, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await (await p.Warehouse(ct)).Release(r.CommandId, id, r.ExpectedVersion, ct)))).WithResource("wms.outbound", "release", "write", ["warehouse.allocations", "stock.movements", "wms.picking", "wms.cartons"]);
        api.MapPost("/outbound/{id:guid}/claim", async (Guid id, CommandRequest r, WebBusinessOperations p, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await (await p.Warehouse(ct)).Claim(r.CommandId, id, r.ExpectedVersion, ct)))).WithResource("wms.outbound", "claim", "write", ["warehouse.allocations", "stock.movements", "wms.picking", "wms.cartons"]);
        api.MapPost("/outbound/{id:guid}/assign", async (Guid id, AssignRequest r, WebBusinessOperations p, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await (await p.Warehouse(ct)).Assign(r.CommandId, id, r.ExpectedVersion, r.Worker, ct)))).WithResource("wms.outbound", "assign", "write", ["warehouse.allocations", "stock.movements", "wms.picking", "wms.cartons"]);
        api.MapPost("/outbound/{id:guid}/start", async (Guid id, CommandRequest r, WebBusinessOperations p, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await (await p.Warehouse(ct)).Start(r.CommandId, id, r.ExpectedVersion, ct)))).WithResource("wms.outbound", "start", "write", ["warehouse.allocations", "stock.movements", "wms.picking", "wms.cartons"]);
        api.MapPost("/outbound/{id:guid}/confirm-pick", async (Guid id, ConfirmRequest r, WebBusinessOperations p, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await (await p.Warehouse(ct)).ConfirmPick(r.CommandId, id, r.ExpectedVersion, r.LineId, r.GrantId,
                r.Kind, r.Quantity, r.Date, r.Reason, ct)))).WithResource("wms.outbound", "confirm-pick", "write", ["warehouse.allocations", "stock.movements", "wms.picking", "wms.cartons"])
            .WithMetadata(new DERP.Abstractions.Modules.ModuleOperationAdapterMetadata("DERP.WarehouseManagement", DERP.ModuleDeclarations.WarehouseManagementPublicSurface.ConfirmPickOperationId));
        api.MapPost("/outbound/{id:guid}/cartons", async (Guid id, CartonRequest r, WebBusinessOperations p, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await (await p.Warehouse(ct)).AddCarton(r.CommandId, id, r.ExpectedVersion, r.CartonId, r.Label, ct)))).WithResource("wms.outbound", "cartons", "write", ["warehouse.allocations", "stock.movements", "wms.picking", "wms.cartons"]);
        api.MapPost("/outbound/{id:guid}/pack", async (Guid id, PackRequest r, WebBusinessOperations p, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await (await p.Warehouse(ct)).Pack(r.CommandId, id, r.ExpectedVersion, r.CartonId, r.LineId, r.Quantity, ct)))).WithResource("wms.outbound", "pack", "write", ["warehouse.allocations", "stock.movements", "wms.picking", "wms.cartons"]);
        api.MapPost("/outbound/{id:guid}/close-carton", async (Guid id, CloseRequest r, WebBusinessOperations p, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await (await p.Warehouse(ct)).CloseCarton(r.CommandId, id, r.ExpectedVersion, r.CartonId, r.Closed, ct)))).WithResource("wms.outbound", "close-carton", "write", ["warehouse.allocations", "stock.movements", "wms.picking", "wms.cartons"]);
        api.MapPost("/outbound/{id:guid}/ready", async (Guid id, CommandRequest r, WebBusinessOperations p, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await (await p.Warehouse(ct)).Ready(r.CommandId, id, r.ExpectedVersion, ct)))).WithResource("wms.outbound", "ready", "write", ["warehouse.allocations", "stock.movements", "wms.picking", "wms.cartons"]);
        api.MapPost("/outbound/{id:guid}/reopen", async (Guid id, CommandRequest r, WebBusinessOperations p, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await (await p.Warehouse(ct)).Reopen(r.CommandId, id, r.ExpectedVersion, ct)))).WithResource("wms.outbound", "reopen", "write", ["warehouse.allocations", "stock.movements", "wms.picking", "wms.cartons"]);
        api.MapPost("/outbound/{id:guid}/cancel", async (Guid id, CancelRequest r, WebBusinessOperations p, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await (await p.Warehouse(ct)).Cancel(r.CommandId, id, r.ExpectedVersion, r.Reason, ct)))).WithResource("wms.outbound", "cancel", "write", ["warehouse.allocations", "stock.movements", "wms.picking", "wms.cartons"]);
        api.MapPost("/outbound/{id:guid}/dispatch", async (Guid id, DispatchRequest r, WebBusinessOperations p, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await (await p.Warehouse(ct)).Dispatch(r.CommandId, id, r.ExpectedVersion, r.Date, r.FreightProvider, ct)))).WithResource("wms.outbound", "dispatch", "write", ["warehouse.allocations", "stock.movements", "wms.picking", "wms.cartons"]);
        api.MapPut("/warehouses/{id:guid}/execution-policy", async (Guid id, PolicyRequest r, WebBusinessOperations p, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await (await p.Warehouse(ct)).SetPolicy(r.CommandId, id, r.ExpectedVersion, r.RequirePicking, r.RequirePacking, ct)))).WithResource("wms.execution-policy", "set-policy", "write", ["warehouse.warehouses"]);
        return endpoints;
    }
}
