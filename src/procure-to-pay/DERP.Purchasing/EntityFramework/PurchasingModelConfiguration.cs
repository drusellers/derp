using DERP.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DERP.Purchasing;

internal sealed class PurchaseOrderConfiguration : IEntityTypeConfiguration<PurchaseOrder>
{
    public void Configure(EntityTypeBuilder<PurchaseOrder> builder)
    {
        builder.ToTable("purchase_orders", table =>
            table.HasCheckConstraint("ck_purchase_orders_number", "btrim(order_number) <> ''"));
        PurchasingColumns.Configure(builder);
        builder.Property(e => e.Number).HasColumnName("order_number").HasMaxLength(50).IsRequired()
            .HasSentinel(string.Empty)
            .HasDefaultValueSql("replace(format('%6s', nextval('purchasing.purchase_order_number_seq')), ' ', '0')");
        builder.HasIndex(e => e.Number).IsUnique();
        builder.Property(e => e.VendorId).HasColumnName("vendor_id");
        builder.Property(e => e.OrderDate).HasColumnName("order_date");
        builder.Property(e => e.Status).HasColumnName("status");
        builder.ToTable(t => t.HasCheckConstraint("ck_purchase_orders_status", "status IN (0,1,2,3,4,5)"));
        builder.HasOne<VendorReference>().WithMany().HasForeignKey(e => e.VendorId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(e => e.Lines).WithOne().HasForeignKey(e => e.PurchaseOrderId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(e => e.Lines).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class PurchaseOrderLineConfiguration : IEntityTypeConfiguration<PurchaseOrderLine>
{
    public void Configure(EntityTypeBuilder<PurchaseOrderLine> builder)
    {
        builder.ToTable("purchase_order_lines", table =>
        {
            table.HasCheckConstraint("ck_purchase_order_lines_number", "line_number > 0");
            table.HasCheckConstraint("ck_purchase_order_lines_quantity", "quantity > 0 AND quantity <> 'NaN'::numeric");
            table.HasCheckConstraint("ck_purchase_order_lines_cost", "unit_cost >= 0 AND unit_cost <> 'NaN'::numeric");
        });
        PurchasingColumns.Configure(builder);
        builder.Property(e => e.PurchaseOrderId).HasColumnName("purchase_order_id");
        builder.Property(e => e.LineNumber).HasColumnName("line_number");
        builder.Property(e => e.ItemId).HasColumnName("item_id");
        builder.Property(e => e.Quantity).HasColumnName("quantity").HasPrecision(19, 4);
        builder.Property(e => e.UnitCost).HasColumnName("unit_cost").HasPrecision(19, 4);
        builder.Property(e => e.VendorItemNumber).HasColumnName("vendor_item_number").HasMaxLength(100);
        builder.HasIndex(e => new { e.PurchaseOrderId, e.LineNumber }).IsUnique();
        builder.HasOne<ItemReference>().WithMany().HasForeignKey(e => e.ItemId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal static class PurchasingColumns
{
    internal static void Configure<T>(EntityTypeBuilder<T> builder) where T : Entity<Guid>
    {
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(e => e.CreatedAt).HasColumnName("created_at");
        builder.Property(e => e.CreatedBy).HasColumnName("created_by");
        builder.Property(e => e.ModifiedAt).HasColumnName("modified_at");
        builder.Property(e => e.ModifiedBy).HasColumnName("modified_by");
        builder.Property(e => e.Version).HasColumnName("version");
    }
}
