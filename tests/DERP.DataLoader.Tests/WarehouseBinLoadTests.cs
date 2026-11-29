using DERP.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace DERP.DataLoader.Tests;

public sealed partial class LoadTests
{
    [Test, Category("WarehouseParity")]
    public async Task Explicit_DEFAULT_is_not_duplicated_and_unchanged_load_preserves_bin_versions()
    {
        await Loader().LoadAsync(fixture.Directory);
        var warehouses = await Warehouses.Warehouses.AsNoTracking().Include(w => w.Bins).ToListAsync();
        Assert.That(warehouses.Sum(w => w.Bins.Count), Is.EqualTo(3));
        foreach (var warehouse in warehouses)
            Assert.That(warehouse.Bins.Single(b => b.Code == "DEFAULT").Id, Is.EqualTo(warehouse.DefaultBinId));
        var before = await Warehouses.Bins.AsNoTracking().OrderBy(b => b.Id).Select(b => new { b.Id, b.Version }).ToArrayAsync();
        await Loader().LoadAsync(fixture.Directory);
        Assert.That(await Warehouses.Bins.AsNoTracking().OrderBy(b => b.Id).Select(b => new { b.Id, b.Version }).ToArrayAsync(), Is.EqualTo(before));
    }

    [Test, Category("WarehouseParity")]
    public async Task Loader_selects_replacement_before_deactivating_old_default()
    {
        await Loader().LoadAsync(fixture.Directory);
        fixture.Change("warehouses.json", n =>
        {
            n["items"]![0]!["defaultBin"] = "A-01";
            n["items"]![0]!["bins"]![0]!["isActive"] = false;
        });
        await Loader().LoadAsync(fixture.Directory);
        var warehouse = await Warehouses.Warehouses.AsNoTracking().Include(w => w.Bins).SingleAsync(w => w.Code == "MAIN");
        Assert.That(warehouse.DefaultBinId, Is.EqualTo(warehouse.Bins.Single(b => b.Code == "A-01").Id));
        Assert.That(warehouse.Bins.Single(b => b.Code == "DEFAULT").IsActive, Is.False);
    }

    [Test, Category("WarehouseParity")]
    public void Missing_owned_default_rejects_the_whole_import()
    {
        fixture.Change("warehouses.json", n => n["items"]![0]!["defaultBin"] = "MISSING");
        var error = Assert.ThrowsAsync<DataLoadException>(() => Loader().LoadAsync(fixture.Directory));
        Assert.That(error!.Diagnostics.Any(d => d.Code == "default-bin"), Is.True);
        Assert.That(Warehouses.Warehouses.Count(), Is.Zero);
        Assert.That(Customers.Customers.Count(), Is.Zero);
    }

    private sealed class WarehouseOnlyDeny : IOperationAuthorizer
    {
        public Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken cancellationToken = default) =>
            Task.FromResult(operation != "MaintainWarehouse");
    }

    [Test, Category("WarehouseParity")]
    public void Loader_cannot_bypass_warehouse_maintenance_authorization()
    {
        Assert.ThrowsAsync<UnauthorizedAccessException>(() => Loader(new WarehouseOnlyDeny()).LoadAsync(fixture.Directory));
        Assert.That(Warehouses.Warehouses.Count(), Is.Zero);
        Assert.That(Customers.Customers.Count(), Is.Zero);
    }
}
