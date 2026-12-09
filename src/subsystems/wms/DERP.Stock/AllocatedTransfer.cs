using System.Text.Json;
using DERP.Inventory;
using DERP.Warehouse;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace DERP.Stock;

public sealed partial class StockOperations
{
    /// <summary>Move protected stock and replace its reservation atomically. Never exposes a reservation bypass.</summary>
    internal async Task<(StockMovement Movement, AllocationGrant Grant)> MoveAllocatedInTransaction(
        StockRequest request, Guid workId, Guid grantId, InventoryDbContext inventory,
        WarehouseDbContext warehouses, StockDbContext stock, CancellationToken ct)
    {
        request = request.Canonical();
        if (request.Kind != StockMovementKind.Transfer || workId == Guid.Empty)
            throw new ArgumentException("A work-owned transfer is required.");
        if (stock.Database.CurrentTransaction is null || warehouses.Database.CurrentTransaction is null
            || !ReferenceEquals(stock.Database.CurrentTransaction.GetDbTransaction(), warehouses.Database.CurrentTransaction.GetDbTransaction()))
            throw new InvalidOperationException("Stock and reservation relocation require one transaction.");
        await Authorize(request, ct);
        await Require("MoveAllocation", grantId, ct);
        await Require("MoveAllocation", workId, ct);
        await StockAvailability.LockItems(inventory, [request.ItemId], ct);
        var grant = await warehouses.AllocationGrants.SingleAsync(g => g.Id == grantId, ct);
        await Require("MoveAllocation", grant.OrderId, ct);
        var destination = await warehouses.Bins.SingleAsync(b => b.Id == request.DestinationBinId, ct);
        if (grant.WorkId != workId || grant.ItemId != request.ItemId || grant.BinId != request.SourceBinId
            || destination.WarehouseId != grant.WarehouseId)
            throw new InvalidOperationException("Transfer must follow this work's exact reservation within its warehouse.");
        var remaining = await warehouses.OutstandingAllocations().Where(g => g.Id == grantId)
            .Select(g => g.Outstanding).SingleOrDefaultAsync(ct);
        if (remaining < request.Quantity) throw new InvalidOperationException("Reservation no longer covers the transfer.");
        var evidence = JsonSerializer.Serialize(new { workId, FromGrantId = grantId, MovementId = request.CommandId });
        warehouses.Add(new AllocationEvent(request.CommandId, grantId, AllocationEventKind.Released, request.Quantity, evidence));
        await warehouses.SaveAllocations(ct);
        var movement = await PostInTransaction(request, inventory, warehouses, stock, ct, new(workId, [new("oms.sales.order", grant.OrderId)]));
        var relocated = new AllocationGrant(Guid.NewGuid(), request.CommandId, grant.OrderId, grant.OrderLineId,
            grant.ItemId, grant.WarehouseId, destination.Id, request.Quantity, evidence, workId);
        warehouses.Add(relocated);
        await warehouses.SaveAllocations(ct);
        return (movement, relocated);
    }
}
