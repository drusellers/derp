using DERP.Data;
using Microsoft.EntityFrameworkCore;

namespace DERP.Sales;

public sealed class SalesDbContext(DbContextOptions<SalesDbContext> options) : DerpDbContext(options)
{
    public const string Schema = "sales";
    protected override string? DefaultSchema => Schema;
    public DbSet<SalesOrder> SalesOrders => Set<SalesOrder>();
    public DbSet<SalesOrderLine> SalesOrderLines => Set<SalesOrderLine>();

    protected override void ConfigureModel(ModelBuilder modelBuilder)
    {
        modelBuilder.HasSequence<long>("sales_order_number_seq", Schema).StartsAt(1);

        // Key-only mappings establish real cross-schema FKs without owning master tables
        // or taking dependencies on the Customers/Inventory implementation assemblies.
        modelBuilder.Entity<CustomerReference>(builder =>
        {
            builder.ToTable("customers", "customers", table => table.ExcludeFromMigrations());
            builder.HasKey(e => e.Id);
            builder.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
        });
        modelBuilder.Entity<ItemReference>(builder =>
        {
            builder.ToTable("items", "inventory", table => table.ExcludeFromMigrations());
            builder.HasKey(e => e.Id);
            builder.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
        });
    }
}

internal sealed class CustomerReference { public Guid Id { get; set; } }
internal sealed class ItemReference { public Guid Id { get; set; } }
