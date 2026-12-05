using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DERP.Purchasing;

internal sealed class ReceivingBinConfiguration : IEntityTypeConfiguration<PurchaseReceiptBin>
{
    public void Configure(EntityTypeBuilder<PurchaseReceiptBin> b)
    {
        b.ToTable("purchase_receipt_bins", t => t.HasCheckConstraint("ck_receipt_bin_quantity", "quantity > 0 AND quantity <> 'NaN'::numeric"));
        ReceivingColumns.Configure(b);
        b.Property(e => e.Quantity).HasPrecision(19, 4);
        b.Property(e => e.WarehouseCode).HasMaxLength(50).IsRequired();
        b.Property(e => e.BinCode).HasMaxLength(50).IsRequired();
        b.Property(e => e.BinName).HasMaxLength(200).IsRequired();
        b.HasIndex(e => new { e.PurchaseReceiptLineId, e.BinId }).IsUnique();
        b.HasIndex(e => e.StockMovementId).IsUnique();
        b.HasOne<BinReference>().WithMany().HasForeignKey(e => new { e.WarehouseId, e.BinId })
            .HasPrincipalKey(e => new { e.WarehouseId, e.Id }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<MovementReference>().WithMany().HasForeignKey(e => e.StockMovementId).OnDelete(DeleteBehavior.Restrict);
    }
}
