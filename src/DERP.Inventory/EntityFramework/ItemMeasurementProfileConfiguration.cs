using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DERP.Inventory;

internal sealed class ItemMeasurementProfileConfiguration : IEntityTypeConfiguration<ItemMeasurementProfile>
{
    public void Configure(EntityTypeBuilder<ItemMeasurementProfile> builder)
    {
        builder.ToTable("item_measurement_profiles", table =>
        {
            table.HasCheckConstraint("ck_item_measurements_presentation", "presentation = 'Packaged'");
            table.HasCheckConstraint("ck_item_measurements_quantity", "quantity > 0 AND quantity <> 'NaN'::numeric");
            foreach (var column in new[] { "height", "width", "length", "weight" })
                table.HasCheckConstraint($"ck_item_measurements_{column}", $"{column} > 0 AND {column} <> 'NaN'::numeric");
            table.HasCheckConstraint("ck_item_measurements_dimension_unit",
                "dimension_unit IN ('Millimeter', 'Centimeter', 'Meter', 'Inch', 'Foot')");
            table.HasCheckConstraint("ck_item_measurements_weight_unit",
                "weight_unit IN ('Gram', 'Kilogram', 'Ounce', 'Pound')");
        });
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(p => p.ItemId).HasColumnName("item_id");
        builder.Property(p => p.Presentation).HasColumnName("presentation").HasConversion<string>().HasMaxLength(20);
        builder.Property(p => p.Quantity).HasColumnName("quantity").HasPrecision(19, 4);
        builder.Property(p => p.Height).HasColumnName("height").HasPrecision(10, 4);
        builder.Property(p => p.Width).HasColumnName("width").HasPrecision(10, 4);
        builder.Property(p => p.Length).HasColumnName("length").HasPrecision(10, 4);
        builder.Property(p => p.Weight).HasColumnName("weight").HasPrecision(10, 4);
        builder.Property(p => p.DimensionUnit).HasColumnName("dimension_unit").HasConversion<string>().HasMaxLength(20);
        builder.Property(p => p.WeightUnit).HasColumnName("weight_unit").HasConversion<string>().HasMaxLength(20);
        builder.Ignore(p => p.BoundingVolume);
        builder.Ignore(p => p.BoundingVolumeUnit);
        builder.HasOne<Item>().WithMany(i => i.MeasurementProfiles).HasForeignKey(p => p.ItemId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(p => new { p.ItemId, p.Presentation, p.Quantity }).IsUnique()
            .HasDatabaseName("ux_item_measurements_scope");
        builder.Property(p => p.CreatedAt).HasColumnName("created_at");
        builder.Property(p => p.CreatedBy).HasColumnName("created_by");
        builder.Property(p => p.ModifiedAt).HasColumnName("modified_at");
        builder.Property(p => p.ModifiedBy).HasColumnName("modified_by");
        builder.Property(p => p.Version).HasColumnName("version");
    }
}
