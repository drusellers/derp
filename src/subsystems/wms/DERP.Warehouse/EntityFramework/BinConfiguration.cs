using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DERP.Warehouse;

internal sealed class BinConfiguration : IEntityTypeConfiguration<Bin>
{
    public void Configure(EntityTypeBuilder<Bin> builder)
    {
        builder.ToTable("bins", table =>
        {
            table.HasCheckConstraint("ck_bins_code", "bin_code ~ '^[A-Z0-9][A-Z0-9._-]{0,49}$'");
            table.HasCheckConstraint("ck_bins_name", "btrim(name) <> ''");
        });
        builder.HasKey(b => b.Id);
        builder.HasAlternateKey(b => new { b.WarehouseId, b.Id });
        builder.Property(b => b.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(b => b.WarehouseId).HasColumnName("warehouse_id");
        builder.Property(b => b.Code).HasColumnName("bin_code").HasMaxLength(50).IsRequired();
        builder.Property(b => b.Name).HasColumnName("name").HasMaxLength(200).IsRequired();
        builder.Property(b => b.IsActive).HasColumnName("is_active");
        builder.HasIndex(b => new { b.WarehouseId, b.Code }).IsUnique().HasDatabaseName("ux_bins_warehouse_code");
        builder.HasOne<WarehouseFacility>().WithMany(w => w.Bins)
            .HasForeignKey(b => b.WarehouseId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(b => b.CreatedAt).HasColumnName("created_at");
        builder.Property(b => b.CreatedBy).HasColumnName("created_by");
        builder.Property(b => b.ModifiedAt).HasColumnName("modified_at");
        builder.Property(b => b.ModifiedBy).HasColumnName("modified_by");
        builder.Property(b => b.Version).HasColumnName("version");
    }
}
