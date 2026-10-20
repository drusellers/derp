using DERP.Data;
using Microsoft.EntityFrameworkCore;

namespace DERP.Customers;

public sealed class CustomersDbContext(DbContextOptions<CustomersDbContext> options) : DerpDbContext(options)
{
    public const string Schema = "customers";
    protected override string? DefaultSchema => Schema;

    public DbSet<Customer> Customers => Set<Customer>();

    protected override void ConfigureModel(ModelBuilder modelBuilder)
    {
        modelBuilder.HasSequence<long>("customer_number_seq", Schema).StartsAt(1);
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
        if (ChangeTracker.Entries<Customer>().Any(e => e.State == EntityState.Deleted))
            throw new InvalidOperationException("Customers are retained for document history; deactivate them instead of deleting.");
    }
}
