using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DERP.Warehouse;

internal sealed class WarehouseConfiguration : IEntityTypeConfiguration<WarehouseFacility>
{
    public void Configure(EntityTypeBuilder<WarehouseFacility> builder)
    {
        builder.ToTable("warehouses", table =>
        {
            table.HasCheckConstraint("ck_warehouses_code", "warehouse_code ~ '^[A-Z0-9][A-Z0-9._-]{0,49}$'");
            table.HasCheckConstraint("ck_warehouses_name", "btrim(name) <> ''");
        });
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(c => c.Code).HasColumnName("warehouse_code")
            .HasMaxLength(WarehouseFacility.CodeMaxLength).IsRequired()
            .HasSentinel(string.Empty)
            // format's width is a minimum: unlike lpad(..., 6), it never truncates larger codes.
            .HasDefaultValueSql("replace(format('%6s', nextval('warehouse.warehouse_code_seq')), ' ', '0')");
        builder.HasIndex(c => c.Code).IsUnique().HasDatabaseName("ux_warehouses_code");
        builder.Property(c => c.Name).HasColumnName("name").HasMaxLength(WarehouseFacility.NameMaxLength).IsRequired();
        builder.Property(c => c.IsActive).HasColumnName("is_active");
        builder.Property(c => c.RequirePicking).HasColumnName("require_picking").HasDefaultValue(false);
        builder.Property(c => c.RequirePacking).HasColumnName("require_packing").HasDefaultValue(false);
        builder.Property(c => c.AddressJson).HasColumnName("address").HasColumnType("jsonb");
        builder.Property(c => c.DefaultBinId).HasColumnName("default_bin_id").IsRequired();
        builder.Navigation(c => c.Bins).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.Property(c => c.CreatedAt).HasColumnName("created_at");
        builder.Property(c => c.CreatedBy).HasColumnName("created_by");
        builder.Property(c => c.ModifiedAt).HasColumnName("modified_at");
        builder.Property(c => c.ModifiedBy).HasColumnName("modified_by");
        builder.Property(c => c.Version).HasColumnName("version");
    }
}
