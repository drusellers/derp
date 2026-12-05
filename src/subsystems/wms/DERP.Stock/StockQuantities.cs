namespace DERP.Stock;

public sealed record WarehouseQuantity
{
    public Guid ItemId { get; init; }
    public Guid WarehouseId { get; init; }
    public decimal Quantity { get; init; }
}

public sealed record BinQuantity
{
    public Guid ItemId { get; init; }
    public Guid BinId { get; init; }
    public Guid WarehouseId { get; init; }
    public decimal Quantity { get; init; }
}

/// <summary>Composable physical warehouse totals, without subtracting sales demand or allocations.</summary>
public static class StockQuantities
{
    public static IQueryable<StockMovement> InWarehouse(this StockDbContext db, Guid warehouseId) =>
        db.Movements.Where(m => db.Set<StockBinReference>().Any(b => b.WarehouseId == warehouseId
            && (m.SourceBinId == b.Id || m.DestinationBinId == b.Id)));

    public static IQueryable<BinQuantity> ByBin(this StockDbContext db)
    {
        var incoming = from m in db.Movements
            join bin in db.Set<StockBinReference>() on m.DestinationBinId equals (Guid?)bin.Id
            select new { m.ItemId, BinId = bin.Id, bin.WarehouseId, m.Quantity };
        var outgoing = from m in db.Movements
            join bin in db.Set<StockBinReference>() on m.SourceBinId equals (Guid?)bin.Id
            select new { m.ItemId, BinId = bin.Id, bin.WarehouseId, Quantity = -m.Quantity };
        return incoming.Concat(outgoing).GroupBy(q => new { q.ItemId, q.BinId, q.WarehouseId })
            .Select(g => new BinQuantity { ItemId = g.Key.ItemId, BinId = g.Key.BinId,
                WarehouseId = g.Key.WarehouseId, Quantity = g.Sum(q => q.Quantity) });
    }

    public static IQueryable<WarehouseQuantity> ByWarehouse(this StockDbContext db)
    {
        var incoming = from movement in db.Movements
            join bin in db.Set<StockBinReference>() on movement.DestinationBinId equals (Guid?)bin.Id
            select new { movement.ItemId, bin.WarehouseId, movement.Quantity };
        var outgoing = from movement in db.Movements
            join bin in db.Set<StockBinReference>() on movement.SourceBinId equals (Guid?)bin.Id
            select new { movement.ItemId, bin.WarehouseId, Quantity = -movement.Quantity };
        return incoming.Concat(outgoing).GroupBy(q => new { q.ItemId, q.WarehouseId })
            .Select(g => new WarehouseQuantity { ItemId = g.Key.ItemId, WarehouseId = g.Key.WarehouseId, Quantity = g.Sum(q => q.Quantity) });
    }
}
