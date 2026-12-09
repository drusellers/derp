using System.Text.Json;
using DERP.Inventory;
using DERP.Warehouse;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace DERP.Stock;

public sealed partial class StockOperations
{
    // No public override flag. Only the trusted shipment coordinator can consume exact retained grants.
    internal async Task<StockMovement> IssueAllocatedInTransaction(StockRequest request, Guid commandId,
        Guid orderId, Guid lineId, IReadOnlyList<AllocationConsumption> consumption,
        InventoryDbContext inventory, WarehouseDbContext warehouses, StockDbContext stock, CancellationToken ct, Guid? workId = null)
    {
        request = request.Canonical();
        if (request.Kind != StockMovementKind.Issue || commandId == Guid.Empty || consumption.Count == 0
            || consumption.Select(c => c.GrantId).Distinct().Count() != consumption.Count
            || consumption.Sum(c => c.Quantity) != request.Quantity)
            throw new ArgumentException("A shipment issue must consume exact grant quantities.");
        foreach (var entry in consumption) AllocationPolicy.RequireQuantity(entry.Quantity);
        if (stock.Database.CurrentTransaction is null || warehouses.Database.CurrentTransaction is null
            || !ReferenceEquals(stock.Database.CurrentTransaction.GetDbTransaction(), warehouses.Database.CurrentTransaction.GetDbTransaction()))
            throw new InvalidOperationException("Allocation consumption and Stock must share one transaction.");
        await Authorize(request, ct);
        await Require("ConsumeAllocation", orderId, ct);
        await Require("ConsumeAllocation", request.ItemId, ct);
        await Require("ConsumeAllocation", request.SourceBinId!.Value, ct);
        foreach (var entry in consumption) await Require("ConsumeAllocation", entry.GrantId, ct);
        await StockAvailability.LockItems(inventory, [request.ItemId], ct);

        var ids = consumption.Select(c => c.GrantId).ToArray();
        var grants = await warehouses.AllocationGrants.Where(g => ids.Contains(g.Id)).ToListAsync(ct);
        if (grants.Count != ids.Length || grants.Any(g => g.OrderId != orderId || g.OrderLineId != lineId
            || g.ItemId != request.ItemId || g.BinId != request.SourceBinId || g.WorkId != workId))
            throw new InvalidOperationException("Allocation does not belong to this shipment line/item/bin.");
        var existing = await stock.Movements.SingleOrDefaultAsync(m => m.Id == request.CommandId, ct);
        if (existing is not null)
        {
            var events = await warehouses.AllocationEvents.Where(e => e.StockMovementId == request.CommandId).ToListAsync(ct);
            if (!existing.Matches(request, Actor()) || events.Any(e => e.CommandId != commandId || e.ShipmentId != commandId
                || e.Kind != AllocationEventKind.Consumed)
                || !events.OrderBy(e => e.GrantId).Select(e => (e.GrantId, e.Quantity))
                    .SequenceEqual(consumption.OrderBy(c => c.GrantId).Select(c => (c.GrantId, c.Quantity))))
                throw new InvalidOperationException("Movement ID belongs to another allocation consumption.");
            return existing;
        }

        var outstanding = await warehouses.OutstandingAllocations().Where(g => ids.Contains(g.Id))
            .ToDictionaryAsync(g => g.Id, g => g.Outstanding, ct);
        foreach (var entry in consumption)
        {
            if (entry.Quantity > outstanding.GetValueOrDefault(entry.GrantId))
                throw new InvalidOperationException("Allocation quantity was already released or consumed.");
            warehouses.Add(new AllocationEvent(commandId, entry.GrantId, AllocationEventKind.Consumed, entry.Quantity,
                JsonSerializer.Serialize(new { orderId, lineId, request.ItemId, request.SourceBinId, Before = outstanding[entry.GrantId] }),
                commandId, request.CommandId));
        }
        // Reduced reservations and the issue commit together. Failure rolls both back.
        await warehouses.SaveAllocations(ct);
        return await PostInTransaction(request, inventory, warehouses, stock, ct, new(commandId,
            [new("oms.sales.order", orderId), new("oms.sales.shipment", commandId)]));
    }
}
