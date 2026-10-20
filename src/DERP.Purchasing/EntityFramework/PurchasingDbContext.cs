using DERP.Data;
using Microsoft.EntityFrameworkCore;

namespace DERP.Purchasing;

public sealed class PurchasingDbContext(DbContextOptions<PurchasingDbContext> options) : DerpDbContext(options)
{
    public const string Schema = "purchasing";
    protected override string? DefaultSchema => Schema;
    public DbSet<PurchaseOrder> PurchaseOrders => Set<PurchaseOrder>();
    public DbSet<PurchaseOrderLine> PurchaseOrderLines => Set<PurchaseOrderLine>();

    protected override void ConfigureModel(ModelBuilder modelBuilder)
    {
        modelBuilder.HasSequence<long>("purchase_order_number_seq", Schema).StartsAt(1);

        // Key-only mappings establish real cross-schema FKs without owning master tables
        // or taking dependencies on the Vendors/Inventory implementation assemblies.
        modelBuilder.Entity<VendorReference>(builder =>
        {
            builder.ToTable("vendors", "vendors", table => table.ExcludeFromMigrations());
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

internal sealed class VendorReference { public Guid Id { get; set; } }
internal sealed class ItemReference { public Guid Id { get; set; } }
