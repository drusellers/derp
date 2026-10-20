using DERP.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DERP.Inventory;

internal sealed class ItemConfiguration : IEntityTypeConfiguration<Item>
{
    public void Configure(EntityTypeBuilder<Item> builder)
    {
        builder.ToTable("items", table =>
        {
            table.HasCheckConstraint("ck_items_number", "item_number ~ '^[A-Z0-9][A-Z0-9._-]{0,49}$'");
            table.HasCheckConstraint("ck_items_name", "btrim(name) <> ''");
            table.HasCheckConstraint("ck_items_stocking_unit", "stocking_unit ~ '^[A-Z0-9][A-Z0-9._-]{0,9}$'");
            table.HasCheckConstraint("ck_items_standard_price", "standard_price >= 0 AND standard_price <> 'NaN'::numeric");
        });
        builder.HasKey(i => i.Id);
        builder.Property(i => i.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(i => i.Number).HasColumnName("item_number")
            .HasMaxLength(Item.NumberMaxLength).IsRequired()
            .HasSentinel(string.Empty)
            // Minimum width only; larger sequence values must not be truncated.
            .HasDefaultValueSql("replace(format('%6s', nextval('inventory.item_number_seq')), ' ', '0')");
        builder.HasIndex(i => i.Number).IsUnique().HasDatabaseName("ux_items_number");
        builder.Property(i => i.Name).HasColumnName("name").HasMaxLength(Item.NameMaxLength).IsRequired();
        builder.Property(i => i.StockingUnit).HasColumnName("stocking_unit").HasMaxLength(10).IsRequired().HasDefaultValue("EA");
        builder.Property(i => i.Description).HasColumnName("description").HasColumnType("text");
        builder.Property(i => i.StandardPrice).HasColumnName("standard_price")
            .HasPrecision(DerpDataDefaults.MoneyPrecision, DerpDataDefaults.MoneyScale);
        builder.Property(i => i.CreatedAt).HasColumnName("created_at");
        builder.Property(i => i.CreatedBy).HasColumnName("created_by");
        builder.Property(i => i.ModifiedAt).HasColumnName("modified_at");
        builder.Property(i => i.ModifiedBy).HasColumnName("modified_by");
        builder.Property(i => i.Version).HasColumnName("version");
    }
}
