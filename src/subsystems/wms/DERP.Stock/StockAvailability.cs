using DERP.Inventory;
using DERP.Warehouse;
using Microsoft.EntityFrameworkCore;

namespace DERP.Stock;

public sealed record BinStockPosition(decimal OnHand, decimal Allocated)
{
    public decimal Unallocated => OnHand - Allocated;
}

/// <summary>Shared physical availability facts. Callers authorize resources and hold item locks for writes.</summary>
public static class StockAvailability
{
    public static async Task<BinStockPosition> Read(StockDbContext stock, WarehouseDbContext warehouses,
        Guid itemId, Guid binId, CancellationToken ct = default)
    {
        var onHand = await stock.Movements.Where(m => m.ItemId == itemId)
            .SumAsync(m => (m.DestinationBinId == binId ? m.Quantity : 0m)
                - (m.SourceBinId == binId ? m.Quantity : 0m), ct);
        var allocated = await warehouses.OutstandingAllocations().Where(a => a.ItemId == itemId && a.BinId == binId)
            .SumAsync(a => a.Outstanding, ct);
        return new(onHand, allocated);
    }

    internal static async Task LockItems(InventoryDbContext inventory, IEnumerable<Guid> itemIds, CancellationToken ct)
    {
        var ids = itemIds.Distinct().Order().ToArray();
        await inventory.Items.FromSqlInterpolated(
            $"SELECT * FROM inventory.items WHERE id = ANY({ids}) ORDER BY id FOR UPDATE").LoadAsync(ct);
    }
}

internal sealed record AllocationConsumption(Guid GrantId, decimal Quantity);
