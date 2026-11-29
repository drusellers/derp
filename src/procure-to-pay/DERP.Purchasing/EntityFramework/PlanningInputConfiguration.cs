using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DERP.Purchasing;

internal sealed class PurchaseLineScheduleConfiguration : IEntityTypeConfiguration<PurchaseLineSchedule>
{
    public void Configure(EntityTypeBuilder<PurchaseLineSchedule> b)
    {
        b.ToTable("line_schedules", t => t.HasCheckConstraint("ck_purchase_schedule_identity", "id = purchase_order_line_id"));
        ReceivingColumns.Configure(b);
        b.HasIndex(e => e.PurchaseOrderLineId).IsUnique();
        b.HasOne<PurchaseOrderLine>().WithMany().HasForeignKey(e => e.PurchaseOrderLineId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<WarehouseReference>().WithMany().HasForeignKey(e => e.WarehouseId).OnDelete(DeleteBehavior.Restrict);
    }
}
internal sealed class SupplierItemConfiguration : IEntityTypeConfiguration<SupplierItem>
{
    public void Configure(EntityTypeBuilder<SupplierItem> b)
    {
        b.ToTable("supplier_items", t =>
        {
            t.HasCheckConstraint("ck_supplier_lead_days", "lead_time_days BETWEEN 0 AND 3650");
            t.HasCheckConstraint("ck_supplier_price", "unit_price >= 0 AND unit_price <> 'NaN'::numeric");
            t.HasCheckConstraint("ck_supplier_item_number", "btrim(vendor_item_number) <> '' AND vendor_item_number = btrim(vendor_item_number)");
        });
        ReceivingColumns.Configure(b);
        b.Property(e => e.UnitPrice).HasPrecision(19, 4);
        b.Property(e => e.VendorItemNumber).HasMaxLength(100).IsRequired();
        b.HasIndex(e => new { e.VendorId, e.ItemId }).IsUnique();
        b.HasIndex(e => e.ItemId).IsUnique().HasFilter("is_preferred");
        b.HasOne<VendorReference>().WithMany().HasForeignKey(e => e.VendorId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ItemReference>().WithMany().HasForeignKey(e => e.ItemId).OnDelete(DeleteBehavior.Restrict);
    }
}
