using DERP.Data;
using Microsoft.EntityFrameworkCore;

namespace DERP.Locations;

public sealed class LocationsDbContext(DbContextOptions<LocationsDbContext> options) : DerpDbContext(options)
{
    public const string Schema = "locations";
    protected override string? DefaultSchema => Schema;

    public DbSet<Location> Locations => Set<Location>();

    protected override void ConfigureModel(ModelBuilder modelBuilder)
    {
        modelBuilder.HasSequence<long>("location_code_seq", Schema).StartsAt(1);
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
        if (ChangeTracker.Entries<Location>().Any(e => e.State == EntityState.Deleted))
            throw new InvalidOperationException("Locations are retained for document history; deactivate them instead of deleting.");
    }
}
