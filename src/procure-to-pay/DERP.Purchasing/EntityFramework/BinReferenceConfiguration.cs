using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DERP.Purchasing;

internal sealed class BinReference { public Guid Id { get; set; } public Guid WarehouseId { get; set; } }
internal sealed class BinReferenceConfiguration : IEntityTypeConfiguration<BinReference>
{
    public void Configure(EntityTypeBuilder<BinReference> b)
    {
        b.ToTable("bins", "warehouse", t => t.ExcludeFromMigrations());
        b.HasKey(e => e.Id);
        b.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
        b.Property(e => e.WarehouseId).HasColumnName("warehouse_id");
        b.HasAlternateKey(e => new { e.WarehouseId, e.Id });
    }
}
