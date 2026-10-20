using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DERP.Stock;

internal sealed class StockMovementConfiguration : IEntityTypeConfiguration<StockMovement>
{
    public void Configure(EntityTypeBuilder<StockMovement> b)
    {
        b.ToTable("movements", t =>
        {
            t.HasCheckConstraint("ck_stock_quantity", "quantity <> 0 AND quantity <> 'NaN'::numeric AND (kind = 2 OR quantity > 0)");
            t.HasCheckConstraint("ck_stock_shape", """
                (kind IN (0, 2) AND source_location_id IS NULL AND destination_location_id IS NOT NULL)
                OR (kind = 1 AND source_location_id IS NOT NULL AND destination_location_id IS NULL)
                OR (kind = 3 AND source_location_id IS NOT NULL AND destination_location_id IS NOT NULL AND source_location_id <> destination_location_id)
                """);
            t.HasCheckConstraint("ck_stock_reason", "btrim(reason) <> ''");
            t.HasCheckConstraint("ck_stock_unit", "stocking_unit ~ '^[A-Z0-9][A-Z0-9._-]{0,9}$'");
            t.HasCheckConstraint("ck_stock_definition", "definition_version = 1");
        });
        b.HasKey(m => m.Id);
        b.Property(m => m.Id).HasColumnName("id").ValueGeneratedNever();
        b.Property(m => m.Kind).HasColumnName("kind");
        b.Property(m => m.ItemId).HasColumnName("item_id");
        b.Property(m => m.SourceLocationId).HasColumnName("source_location_id");
        b.Property(m => m.DestinationLocationId).HasColumnName("destination_location_id");
        b.Property(m => m.Quantity).HasColumnName("quantity").HasPrecision(19, 4);
        b.Property(m => m.MovementDate).HasColumnName("movement_date");
        b.Property(m => m.Reason).HasColumnName("reason").HasMaxLength(200).IsRequired();
        b.Property(m => m.StockingUnit).HasColumnName("stocking_unit").HasMaxLength(10).IsRequired();
        b.Property(m => m.DefinitionVersion).HasColumnName("definition_version");
        b.Property(m => m.Evidence).HasColumnName("evidence").HasColumnType("jsonb").IsRequired();
        b.Property(m => m.CreatedAt).HasColumnName("created_at");
        b.Property(m => m.CreatedBy).HasColumnName("created_by");
        b.Property(m => m.ModifiedAt).HasColumnName("modified_at");
        b.Property(m => m.ModifiedBy).HasColumnName("modified_by");
        b.Property(m => m.Version).HasColumnName("version");
        b.HasIndex(m => new { m.ItemId, m.SourceLocationId });
        b.HasIndex(m => new { m.ItemId, m.DestinationLocationId });
        b.HasOne<StockItemReference>().WithMany().HasForeignKey(m => m.ItemId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<StockLocationReference>().WithMany().HasForeignKey(m => m.SourceLocationId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<StockLocationReference>().WithMany().HasForeignKey(m => m.DestinationLocationId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class StockItemReference { public Guid Id { get; set; } }
internal sealed class StockLocationReference { public Guid Id { get; set; } }

internal sealed class StockItemReferenceConfiguration : IEntityTypeConfiguration<StockItemReference>
{
    public void Configure(EntityTypeBuilder<StockItemReference> b)
    {
        b.ToTable("items", "inventory", t => t.ExcludeFromMigrations());
        b.HasKey(i => i.Id);
        b.Property(i => i.Id).HasColumnName("id").ValueGeneratedNever();
    }
}

internal sealed class StockLocationReferenceConfiguration : IEntityTypeConfiguration<StockLocationReference>
{
    public void Configure(EntityTypeBuilder<StockLocationReference> b)
    {
        b.ToTable("locations", "locations", t => t.ExcludeFromMigrations());
        b.HasKey(i => i.Id);
        b.Property(i => i.Id).HasColumnName("id").ValueGeneratedNever();
    }
}
