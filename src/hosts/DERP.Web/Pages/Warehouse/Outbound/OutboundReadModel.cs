using DERP.Abstractions;
using DERP.Sales;
using DERP.Warehouse;
using DERP.WarehouseManagement;
using DERP.Web.Operations;
using Microsoft.EntityFrameworkCore;

namespace DERP.Web.Pages.Warehouse.Outbound;

// The operational page and read-only packing slip share exactly the same authorized read.
public sealed record OutboundReadModel(WarehouseExecutionDetail Detail, string OrderNumber,
    string WarehouseCode, IReadOnlyDictionary<Guid, string> BinLabels)
{
    public OutboundShipment Shipment => Detail.Shipment;

    public static async Task<OutboundReadModel> Load(Guid id, WebBusinessOperations processes,
        SalesDbContext sales, WarehouseDbContext warehouses, IOperationAuthorizer authorizer, CancellationToken ct)
    {
        var detail = await (await processes.Warehouse(ct)).Inspect(id, ct);
        var shipment = detail.Shipment;
        if (!await authorizer.IsAllowed("ReadOrder", shipment.OrderId, ct)) throw new UnauthorizedAccessException();
        var orderNumber = await sales.SalesOrders.Where(o => o.Id == shipment.OrderId).Select(o => o.Number).SingleAsync(ct);
        if (!await authorizer.IsAllowed("ReadWarehouse", shipment.WarehouseId, ct)) throw new UnauthorizedAccessException();
        var warehouseCode = await warehouses.Warehouses.Where(w => w.Id == shipment.WarehouseId).Select(w => w.Code).SingleAsync(ct);
        var ids = shipment.Lines.Select(l => l.SourceBinId).Concat(detail.Allocations.Select(g => g.BinId))
            .Concat(shipment.StagingBinId is { } staging ? new[] { staging } : []).Distinct().ToArray();
        foreach (var bin in ids) if (!await authorizer.IsAllowed("ReadWarehouse", bin, ct)) throw new UnauthorizedAccessException();
        var binLabels = await warehouses.Bins.Where(b => ids.Contains(b.Id)).ToDictionaryAsync(b => b.Id, b => b.Code, ct);
        return new(detail, orderNumber, warehouseCode, binLabels);
    }
}

public sealed record OutboundSummary(OutboundReadModel Read, bool PackingSlip);
