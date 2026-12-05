using DERP.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DERP.Sales;

internal sealed class SalesOrderConfiguration : IEntityTypeConfiguration<SalesOrder>
{
    public void Configure(EntityTypeBuilder<SalesOrder> builder)
    {
        builder.ToTable("sales_orders", table =>
            table.HasCheckConstraint("ck_sales_orders_number", "btrim(order_number) <> ''"));
        SalesColumns.Configure(builder);
        builder.Property(e => e.Number).HasColumnName("order_number").HasMaxLength(50).IsRequired()
            .HasSentinel(string.Empty)
            .HasDefaultValueSql("replace(format('%6s', nextval('sales.sales_order_number_seq')), ' ', '0')");
        builder.HasIndex(e => e.Number).IsUnique();
        builder.Property(e => e.CustomerPurchaseOrderNumber).HasColumnName("customer_purchase_order_number").HasMaxLength(50);
        builder.Property(e => e.CustomerId).HasColumnName("customer_id");
        builder.Property(e => e.OrderDate).HasColumnName("order_date");
        builder.Property(e => e.Status).HasColumnName("status");
        builder.ToTable(t => t.HasCheckConstraint("ck_sales_orders_status", "status BETWEEN 0 AND 5"));
        builder.HasOne<CustomerReference>().WithMany().HasForeignKey(e => e.CustomerId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(e => e.Lines).WithOne().HasForeignKey(e => e.SalesOrderId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(e => e.Lines).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class SalesOrderLineConfiguration : IEntityTypeConfiguration<SalesOrderLine>
{
    public void Configure(EntityTypeBuilder<SalesOrderLine> builder)
    {
        builder.ToTable("sales_order_lines", table =>
        {
            table.HasCheckConstraint("ck_sales_order_lines_number", "line_number > 0");
            table.HasCheckConstraint("ck_sales_order_lines_quantity", "quantity > 0 AND quantity <> 'NaN'::numeric");
            table.HasCheckConstraint("ck_sales_order_lines_price", "unit_price >= 0 AND unit_price <> 'NaN'::numeric");
        });
        SalesColumns.Configure(builder);
        builder.Property(e => e.SalesOrderId).HasColumnName("sales_order_id");
        builder.Property(e => e.LineNumber).HasColumnName("line_number");
        builder.Property(e => e.ItemId).HasColumnName("item_id");
        builder.Property(e => e.Quantity).HasColumnName("quantity").HasPrecision(19, 4);
        builder.Property(e => e.UnitPrice).HasColumnName("unit_price").HasPrecision(19, 4);
        builder.HasIndex(e => new { e.SalesOrderId, e.LineNumber }).IsUnique();
        builder.HasOne<ItemReference>().WithMany().HasForeignKey(e => e.ItemId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal static class SalesColumns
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
