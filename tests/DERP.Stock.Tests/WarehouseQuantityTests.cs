using Microsoft.EntityFrameworkCore;

namespace DERP.Stock.Tests;

public sealed class WarehouseQuantityTests
{
    [Test]
    public void Warehouse_rollup_joins_bin_ownership_and_includes_both_transfer_legs()
    {
        using var db = new StockDbContext(new DbContextOptionsBuilder<StockDbContext>()
            .UseNpgsql("Host=localhost;Database=model_only").Options);
        var itemId = Guid.NewGuid();
        var warehouseId = Guid.NewGuid();
        var sql = db.ByWarehouse().Where(q => q.ItemId == itemId && q.WarehouseId == warehouseId).Select(q => q.Quantity).ToQueryString();
        Assert.Multiple(() =>
        {
            Assert.That(sql, Does.Contain("warehouse.bins").And.Contain("UNION ALL"));
            Assert.That(sql, Does.Contain("source_bin_id").And.Contain("destination_bin_id"));
            Assert.That(sql, Does.Contain("warehouse_id"));
            Assert.That(sql, Does.Not.Contain("allocation"));
        });
    }
}
