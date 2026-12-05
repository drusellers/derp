using DERP.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace DERP.Warehouse;

/// <summary>Authorized, version-checked warehouse/bin maintenance. Never posts stock.</summary>
public sealed class WarehouseOperations(WarehouseDbContext db, IOperationAuthorizer authorizer)
{
    public Task<Bin> AddBin(Guid warehouseId, Guid expectedVersion, string code, string name,
        CancellationToken ct = default) => db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
    {
        await Require(warehouseId, ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var warehouse = await Lock(warehouseId, expectedVersion, ct);
        var bin = warehouse.AddBin(code, name);
        warehouse.Version = Guid.NewGuid();
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return bin;
    });

    public Task ChangeDefaultBin(Guid warehouseId, Guid expectedVersion, Guid binId,
        CancellationToken ct = default) => db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
    {
        await Require(warehouseId, ct);
        await Require(binId, ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var warehouse = await Lock(warehouseId, expectedVersion, ct);
        var bin = warehouse.Bins.SingleOrDefault(b => b.Id == binId)
            ?? throw new InvalidOperationException("Choose a bin belonging to this warehouse.");
        warehouse.ChangeDefaultBin(bin);
        warehouse.Version = Guid.NewGuid();
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    });

    public Task EditBin(Guid warehouseId, Guid expectedWarehouseVersion, Guid binId,
        Guid expectedBinVersion, string code, string name, bool active, CancellationToken ct = default) =>
        db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
    {
        await Require(warehouseId, ct);
        await Require(binId, ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var warehouse = await Lock(warehouseId, expectedWarehouseVersion, ct);
        var bin = warehouse.Bins.SingleOrDefault(b => b.Id == binId)
            ?? throw new InvalidOperationException("Choose a bin belonging to this warehouse.");
        if (bin.Version != expectedBinVersion) throw new DbUpdateConcurrencyException("The bin changed. Reload it.");
        bin.ChangeCode(code);
        bin.Rename(name);
        if (active) bin.Activate(); else bin.Deactivate(warehouse);
        warehouse.Version = Guid.NewGuid();
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    });

    private async Task<WarehouseFacility> Lock(Guid id, Guid version, CancellationToken ct)
    {
        // This boundary owns its scoped context; discard predecessor tracking on a whole-operation retry.
        db.ChangeTracker.Clear();
        var warehouse = await db.Warehouses.FromSqlInterpolated(
            $"SELECT * FROM warehouse.warehouses WHERE id = {id} FOR UPDATE")
            .SingleOrDefaultAsync(ct) ?? throw new KeyNotFoundException("Warehouse not found.");
        if (warehouse.Version != version) throw new DbUpdateConcurrencyException("The warehouse changed. Reload it.");
        await db.Entry(warehouse).Collection(w => w.Bins).LoadAsync(ct);
        return warehouse;
    }

    private async Task Require(Guid id, CancellationToken ct)
    {
        if (!await authorizer.IsAllowed("MaintainWarehouse", id, ct))
            throw new UnauthorizedAccessException("Warehouse maintenance is not permitted.");
    }
}
