using DERP.Data;
using Microsoft.EntityFrameworkCore;

namespace DERP.Customers;

public sealed class CustomersDbContext(DbContextOptions<CustomersDbContext> options) : DerpDbContext(options)
{
    public const string Schema = "customers";
    protected override string? DefaultSchema => Schema;

    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<CustomerShipTo> ShipTos => Set<CustomerShipTo>();
    public DbSet<CustomerBillTo> BillTos => Set<CustomerBillTo>();

    protected override void ConfigureModel(ModelBuilder modelBuilder)
    {
        modelBuilder.HasSequence<long>("customer_number_seq", Schema).StartsAt(1);
        ConfigureAddress<CustomerShipTo>(modelBuilder, "ship_tos");
        ConfigureAddress<CustomerBillTo>(modelBuilder, "bill_tos");
    }

    private static void ConfigureAddress<T>(ModelBuilder model, string table) where T : DERP.Data.Entity<Guid>
    {
        var b = model.Entity<T>();
        b.ToTable(table); b.HasKey(e => e.Id); b.Property(e => e.Id).ValueGeneratedNever();
        b.HasAlternateKey("Id", "CustomerId");
        b.HasIndex("CustomerId", "Code").IsUnique();
        b.Property<string>("Code").HasMaxLength(50);
        b.Property<string>("AddressJson").HasColumnType("jsonb");
        b.HasOne<Customer>().WithMany().HasForeignKey("CustomerId").OnDelete(DeleteBehavior.Restrict);
        foreach (var p in b.Metadata.GetProperties())
            p.SetColumnName(string.Concat(p.Name.Select((c,i) => char.IsUpper(c) && i > 0 ? "_" + char.ToLowerInvariant(c) : char.ToLowerInvariant(c).ToString())));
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
        if (ChangeTracker.Entries().Any(e => e.Entity is Customer or CustomerShipTo or CustomerBillTo && e.State == EntityState.Deleted))
            throw new InvalidOperationException("Customers are retained for document history; deactivate them instead of deleting.");
    }
}
