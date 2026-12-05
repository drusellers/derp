using DERP.Data;
using Microsoft.EntityFrameworkCore;

namespace DERP.Inventory;

public sealed class InventoryDbContext(DbContextOptions<InventoryDbContext> options) : DerpDbContext(options)
{
    public const string Schema = "inventory";
    protected override string? DefaultSchema => Schema;
    public DbSet<Item> Items => Set<Item>();
    public DbSet<ItemMeasurementProfile> MeasurementProfiles => Set<ItemMeasurementProfile>();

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
        foreach (var entry in ChangeTracker.Entries<ItemMeasurementProfile>())
            if (entry.State == EntityState.Modified &&
                (entry.Property(p => p.ItemId).IsModified || entry.Property(p => p.Quantity).IsModified ||
                 entry.Property(p => p.Presentation).IsModified))
                throw new InvalidOperationException("A persisted measurement profile's scope cannot be changed; replace the profile.");

        foreach (var entry in ChangeTracker.Entries<Item>())
            if (entry.State == EntityState.Modified && entry.Property(i => i.StockingUnit).IsModified)
                throw new InvalidOperationException("A persisted item's stocking unit cannot be changed.");
    }

    protected override void ConfigureModel(ModelBuilder modelBuilder)
    {
        modelBuilder.HasSequence<long>("item_number_seq", Schema).StartsAt(1);
    }
}
