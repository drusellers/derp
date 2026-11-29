using DERP.Warehouse;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace DERP.Migrations.Tests;

public sealed class WarehouseBaselineTests
{
    [Test]
    public void Fresh_script_creates_bins_and_deferred_default_protection_without_backfill()
    {
        using var context = new WarehouseDbContext(
            ModuleContexts.Options<WarehouseDbContext>(WarehouseDbContext.Schema));
        var sql = context.GetService<IMigrator>().GenerateScript(options: MigrationsSqlGenerationOptions.Idempotent);
        Assert.Multiple(() =>
        {
            Assert.That(sql, Does.Contain("CREATE TABLE warehouse.bins"));
            Assert.That(sql, Does.Contain("default_bin_id").And.Contain("DEFERRABLE INITIALLY DEFERRED"));
            Assert.That(sql, Does.Contain("retain_bin_membership"));
            Assert.That(sql, Does.Not.Contain("UPDATE warehouse.warehouses SET"));
        });
    }
}
