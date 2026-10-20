using DERP.Data;
using Microsoft.EntityFrameworkCore;

namespace DERP.Stock;

public sealed class StockDbContext(DbContextOptions<StockDbContext> options) : DerpDbContext(options)
{
    public const string Schema = "stock";
    protected override string? DefaultSchema => Schema;
    public DbSet<StockMovement> Movements => Set<StockMovement>();
    internal bool Posting { get; set; }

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
        if (ChangeTracker.Entries().Any(e => e.State is EntityState.Modified or EntityState.Deleted
            || e.State == EntityState.Added && (!Posting || e.Entity is not StockMovement)))
            throw new InvalidOperationException("Stock records are immutable; post through StockOperations.");
    }
}
