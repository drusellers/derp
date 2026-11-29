using DERP.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DERP.Purchasing;

internal sealed class ReceivingConfiguration : IEntityTypeConfiguration<PurchaseReceipt>
{
    public void Configure(EntityTypeBuilder<PurchaseReceipt> b)
    {
        b.ToTable("purchase_receipts", t => t.HasCheckConstraint("ck_purchase_receipts_total", "total > 0 AND total <> 'NaN'::numeric"));
        ReceivingColumns.Configure(b);
        b.HasOne<PurchaseOrder>().WithMany().HasForeignKey(e => e.PurchaseOrderId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<JournalReference>().WithMany().HasForeignKey(e => e.JournalEntryId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(e => e.JournalEntryId).IsUnique();
        b.HasMany(e => e.Lines).WithOne().HasForeignKey(e => e.PurchaseReceiptId).OnDelete(DeleteBehavior.Restrict);
        b.Navigation(e => e.Lines).UsePropertyAccessMode(PropertyAccessMode.Field);
        b.Property(e => e.Total).HasPrecision(19, 2);
        b.Property(e => e.Number).HasMaxLength(50).HasSentinel("").HasDefaultValueSql("replace(format('%6s', nextval('purchasing.purchase_receipt_number_seq')), ' ', '0')");
        b.HasIndex(e => e.Number).IsUnique();
    }
}
internal sealed class ReceivingLineConfiguration : IEntityTypeConfiguration<PurchaseReceiptLine>
{
    public void Configure(EntityTypeBuilder<PurchaseReceiptLine> b)
    {
        b.ToTable("purchase_receipt_lines", t => t.HasCheckConstraint("ck_purchase_receipt_lines_values", "quantity > 0 AND quantity <> 'NaN'::numeric AND unit_cost >= 0 AND unit_cost <> 'NaN'::numeric AND amount = round(quantity * unit_cost,2) AND amount >= 0 AND amount <> 'NaN'::numeric"));
        ReceivingColumns.Configure(b);
        b.Property(e => e.Quantity).HasPrecision(19,4); b.Property(e => e.UnitCost).HasPrecision(19,4);
        b.Property(e => e.Amount).HasPrecision(19,2);
        b.Property(e => e.Description).HasMaxLength(200).IsRequired();
        b.Property(e => e.StockingUnit).HasMaxLength(20).IsRequired();
        b.HasIndex(e => new { e.PurchaseReceiptId, e.PurchaseOrderLineId }).IsUnique();
        b.HasAlternateKey(e => new { e.Id, e.WarehouseId });
        b.HasMany(e => e.Bins).WithOne().HasForeignKey(e => new { e.PurchaseReceiptLineId, e.WarehouseId })
            .HasPrincipalKey(e => new { e.Id, e.WarehouseId }).OnDelete(DeleteBehavior.Restrict);
        b.Navigation(e => e.Bins).UsePropertyAccessMode(PropertyAccessMode.Field);
        b.HasOne<PurchaseOrderLine>().WithMany().HasForeignKey(e => e.PurchaseOrderLineId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ItemReference>().WithMany().HasForeignKey(e => e.ItemId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<WarehouseReference>().WithMany().HasForeignKey(e => e.WarehouseId).OnDelete(DeleteBehavior.Restrict);
    }
}
internal sealed class PurchaseOperationConfiguration : IEntityTypeConfiguration<PurchaseOperation>
{
    public void Configure(EntityTypeBuilder<PurchaseOperation> b)
    {
        b.ToTable("purchase_operations"); ReceivingColumns.Configure(b);
        b.Property(e => e.Actor).HasMaxLength(200); b.Property(e => e.Operation).HasMaxLength(80);
        b.Property(e => e.TraceJson).HasColumnType("jsonb"); b.Property(e => e.EvidenceJson).HasColumnType("jsonb");
        b.Property(e => e.Sequence).HasDefaultValueSql("nextval('purchasing.purchase_operation_seq')");
        b.HasIndex(e => e.Sequence).IsUnique();
        b.HasOne<PurchaseOrder>().WithMany().HasForeignKey(e => e.PurchaseOrderId).OnDelete(DeleteBehavior.Restrict);
    }
}
internal static class ReceivingColumns
{
    internal static void Configure<T>(EntityTypeBuilder<T> b) where T : Entity<Guid>
    {
        b.HasKey(e => e.Id); b.Property(e => e.Id).ValueGeneratedNever();
        foreach (var p in b.Metadata.GetProperties())
            p.SetColumnName(string.Concat(p.Name.Select((c,i) => char.IsUpper(c) && i > 0 ? "_" + char.ToLowerInvariant(c) : char.ToLowerInvariant(c).ToString())));
    }
}
internal sealed class JournalReference { public Guid Id { get; set; } }
internal sealed class WarehouseReference { public Guid Id { get; set; } }
internal sealed class MovementReference { public Guid Id { get; set; } }
