using DERP.Data;
using Microsoft.EntityFrameworkCore;

namespace DERP.Vendors;

public sealed class VendorsDbContext(DbContextOptions<VendorsDbContext> options) : DerpDbContext(options)
{
    public const string Schema = "vendors";
    protected override string? DefaultSchema => Schema;

    public DbSet<Vendor> Vendors => Set<Vendor>();

    protected override void ConfigureModel(ModelBuilder modelBuilder)
    {
        modelBuilder.HasSequence<long>("vendor_number_seq", Schema).StartsAt(1);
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
        if (ChangeTracker.Entries<Vendor>().Any(e => e.State == EntityState.Deleted))
            throw new InvalidOperationException("Vendors are retained for document history; deactivate them instead of deleting.");
    }
}
