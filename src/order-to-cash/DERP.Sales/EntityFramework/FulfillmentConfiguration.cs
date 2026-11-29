using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DERP.Sales;

internal sealed class SalesLineScheduleConfiguration : IEntityTypeConfiguration<SalesLineSchedule>
{
    public void Configure(EntityTypeBuilder<SalesLineSchedule> b)
    {
        b.ToTable("line_schedules", t => t.HasCheckConstraint("ck_sales_schedule_identity", "id = sales_order_line_id"));
        SalesColumns.Configure(b);
        b.Property(e => e.SalesOrderLineId).HasColumnName("sales_order_line_id");
        b.Property(e => e.WarehouseId).HasColumnName("warehouse_id");
        b.Property(e => e.NeedDate).HasColumnName("need_date");
        b.HasIndex(e => e.SalesOrderLineId).IsUnique();
        b.HasOne<SalesOrderLine>().WithMany().HasForeignKey(e => e.SalesOrderLineId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<WarehouseReference>().WithMany().HasForeignKey(e => e.WarehouseId).OnDelete(DeleteBehavior.Restrict);
    }
}
internal sealed class ShipmentConfiguration : IEntityTypeConfiguration<Shipment>
{
    public void Configure(EntityTypeBuilder<Shipment> b)
    {
        b.ToTable("shipments"); SalesColumns.Configure(b);
        b.Property(e => e.SalesOrderId).HasColumnName("sales_order_id");
        b.Property(e => e.ShipmentDate).HasColumnName("shipment_date");
        b.Property(e => e.FreightProvider).HasColumnName("freight_provider").HasMaxLength(100);
        b.HasOne<SalesOrder>().WithMany().HasForeignKey(e => e.SalesOrderId).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(e => e.Lines).WithOne().HasForeignKey(e => e.ShipmentId).OnDelete(DeleteBehavior.Restrict);
        b.Navigation(e => e.Lines).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
internal sealed class ShipmentLineConfiguration : IEntityTypeConfiguration<ShipmentLine>
{
    public void Configure(EntityTypeBuilder<ShipmentLine> b)
    {
        b.ToTable("shipment_lines", t => t.HasCheckConstraint("ck_shipment_quantity", "quantity > 0 AND quantity <> 'NaN'::numeric"));
        SalesColumns.Configure(b);
        b.Property(e => e.ShipmentId).HasColumnName("shipment_id");
        b.Property(e => e.SalesOrderLineId).HasColumnName("sales_order_line_id");
        b.Property(e => e.ItemId).HasColumnName("item_id");
        b.Property(e => e.WarehouseId).HasColumnName("warehouse_id");
        b.Property(e => e.StockMovementId).HasColumnName("stock_movement_id");
        b.Property(e => e.BinId).HasColumnName("bin_id");
        b.Property(e => e.Quantity).HasColumnName("quantity").HasPrecision(19,4);
        b.Property(e => e.Description).HasColumnName("description").HasMaxLength(200);
        b.Property(e => e.StockingUnit).HasColumnName("stocking_unit").HasMaxLength(20);
        b.HasIndex(e => e.StockMovementId).IsUnique();
        b.HasIndex(e => new { e.ShipmentId, e.SalesOrderLineId, e.BinId }).IsUnique();
        b.HasOne<BinReference>().WithMany().HasForeignKey(e => e.BinId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<SalesOrderLine>().WithMany().HasForeignKey(e => e.SalesOrderLineId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ItemReference>().WithMany().HasForeignKey(e => e.ItemId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<WarehouseReference>().WithMany().HasForeignKey(e => e.WarehouseId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<MovementReference>().WithMany().HasForeignKey(e => e.StockMovementId).OnDelete(DeleteBehavior.Restrict);
    }
}
internal sealed class WarehouseReference { public Guid Id { get; set; } }
internal sealed class BinReference { public Guid Id { get; set; } }

internal sealed class BinReferenceConfiguration : IEntityTypeConfiguration<BinReference>
{
    public void Configure(EntityTypeBuilder<BinReference> b)
    {
        b.ToTable("bins", "warehouse", t => t.ExcludeFromMigrations());
        b.HasKey(e => e.Id);
        b.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
    }
}
internal sealed class MovementReference { public Guid Id { get; set; } }
