using DERP.Data;
using Microsoft.EntityFrameworkCore;

namespace DERP.Warehouse;

public sealed class WarehouseDbContext(DbContextOptions<WarehouseDbContext> options) : DerpDbContext(options)
{
    public const string Schema = "warehouse";
    protected override string? DefaultSchema => Schema;

    public DbSet<WarehouseFacility> Warehouses => Set<WarehouseFacility>();
    public DbSet<Bin> Bins => Set<Bin>();
    public DbSet<AllocationGrant> AllocationGrants => Set<AllocationGrant>();
    public DbSet<AllocationEvent> AllocationEvents => Set<AllocationEvent>();
    public DbSet<AllocationCommand> AllocationCommands => Set<AllocationCommand>();
    private bool allocationPosting;

    internal async Task SaveAllocations(CancellationToken ct)
    {
        if (Database.CurrentTransaction is null) throw new InvalidOperationException("Allocation writes require a shared transaction.");
        allocationPosting = true;
        try { await SaveChangesAsync(ct); }
        finally { allocationPosting = false; }
    }

    protected override void ConfigureModel(ModelBuilder modelBuilder)
    {
        modelBuilder.HasSequence<long>("warehouse_code_seq", Schema).StartsAt(1);
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        ValidateChanges();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        ValidateChanges();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    private void ValidateChanges()
    {
        var allocations = ChangeTracker.Entries().Where(e => e.Entity is AllocationGrant or AllocationEvent or AllocationCommand);
        if (allocations.Any(e => e.State is EntityState.Modified or EntityState.Deleted
            || e.State == EntityState.Added && !allocationPosting))
            throw new InvalidOperationException("Allocations are immutable; use the authorized allocation workflow.");
        if (ChangeTracker.Entries().Any(e => e.Entity is WarehouseFacility or Bin && e.State == EntityState.Deleted))
            throw new InvalidOperationException("Warehouses and bins are retained for document history; deactivate them instead of deleting.");
        if (ChangeTracker.Entries<Bin>().Any(e => e.State == EntityState.Modified && e.Property(b => b.WarehouseId).IsModified))
            throw new InvalidOperationException("Bin warehouse membership cannot change.");
    }
}
