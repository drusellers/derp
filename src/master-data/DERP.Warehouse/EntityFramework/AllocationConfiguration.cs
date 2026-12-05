using DERP.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DERP.Warehouse;

internal static class AllocationColumns
{
    internal static void Configure<T>(EntityTypeBuilder<T> b) where T : Entity<Guid>
    {
        b.HasKey(e => e.Id);
        b.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
        b.Property(e => e.CreatedAt).HasColumnName("created_at");
        b.Property(e => e.CreatedBy).HasColumnName("created_by");
        b.Property(e => e.ModifiedAt).HasColumnName("modified_at");
        b.Property(e => e.ModifiedBy).HasColumnName("modified_by");
        b.Property(e => e.Version).HasColumnName("version");
    }
}

internal sealed class AllocationGrantConfiguration : IEntityTypeConfiguration<AllocationGrant>
{
    public void Configure(EntityTypeBuilder<AllocationGrant> b)
    {
        b.ToTable("allocation_grants", t => t.HasCheckConstraint("ck_allocation_grant_quantity", "quantity > 0 AND quantity <> 'NaN'::numeric"));
        AllocationColumns.Configure(b);
        b.Property(e => e.CommandId).HasColumnName("command_id");
        b.Property(e => e.OrderId).HasColumnName("order_id");
        b.Property(e => e.OrderLineId).HasColumnName("order_line_id");
        b.Property(e => e.ItemId).HasColumnName("item_id");
        b.Property(e => e.WarehouseId).HasColumnName("warehouse_id");
        b.Property(e => e.BinId).HasColumnName("bin_id");
        b.Property(e => e.WorkId).HasColumnName("work_id");
        b.Property(e => e.Quantity).HasColumnName("quantity").HasPrecision(19, 4);
        b.Property(e => e.EvidenceJson).HasColumnName("evidence").HasColumnType("jsonb");
        b.HasIndex(e => new { e.CommandId, e.OrderLineId, e.BinId }).IsUnique();
        b.HasIndex(e => new { e.ItemId, e.BinId });
        b.HasIndex(e => e.WorkId);
        b.HasIndex(e => new { e.OrderId, e.OrderLineId });
        b.HasOne<Bin>().WithMany().HasForeignKey(e => new { e.WarehouseId, e.BinId })
            .HasPrincipalKey(e => new { e.WarehouseId, e.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class AllocationEventConfiguration : IEntityTypeConfiguration<AllocationEvent>
{
    public void Configure(EntityTypeBuilder<AllocationEvent> b)
    {
        b.ToTable("allocation_events", t =>
        {
            t.HasCheckConstraint("ck_allocation_event_quantity", "quantity > 0 AND quantity <> 'NaN'::numeric");
            t.HasCheckConstraint("ck_allocation_event_shape", "(kind=0 AND shipment_id IS NULL AND stock_movement_id IS NULL) OR (kind=1 AND shipment_id IS NOT NULL AND stock_movement_id IS NOT NULL)");
        });
        AllocationColumns.Configure(b);
        b.Property(e => e.CommandId).HasColumnName("command_id");
        b.Property(e => e.GrantId).HasColumnName("grant_id");
        b.Property(e => e.Kind).HasColumnName("kind");
        b.Property(e => e.Quantity).HasColumnName("quantity").HasPrecision(19, 4);
        b.Property(e => e.ShipmentId).HasColumnName("shipment_id");
        b.Property(e => e.StockMovementId).HasColumnName("stock_movement_id");
        b.Property(e => e.EvidenceJson).HasColumnName("evidence").HasColumnType("jsonb");
        b.HasIndex(e => new { e.CommandId, e.GrantId }).IsUnique();
        b.HasIndex(e => e.GrantId);
        b.HasOne<AllocationGrant>().WithMany().HasForeignKey(e => e.GrantId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class AllocationCommandConfiguration : IEntityTypeConfiguration<AllocationCommand>
{
    public void Configure(EntityTypeBuilder<AllocationCommand> b)
    {
        b.ToTable("allocation_commands");
        AllocationColumns.Configure(b);
        b.Property(e => e.OrderId).HasColumnName("order_id");
        b.Property(e => e.Operation).HasColumnName("operation").HasMaxLength(100);
        b.Property(e => e.Request).HasColumnName("request");
        b.Property(e => e.Actor).HasColumnName("actor").HasMaxLength(200);
        b.Property(e => e.GraphId).HasColumnName("graph_id").HasMaxLength(100);
        b.Property(e => e.GraphVersion).HasColumnName("graph_version");
        b.Property(e => e.EvaluationJson).HasColumnName("evaluation").HasColumnType("jsonb");
        b.Property(e => e.EvidenceJson).HasColumnName("evidence").HasColumnType("jsonb");
        b.HasIndex(e => e.OrderId);
    }
}
