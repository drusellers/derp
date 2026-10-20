using DERP.Data;
using Microsoft.EntityFrameworkCore;

namespace DERP.Sales;

public sealed class SalesDbContext(DbContextOptions<SalesDbContext> options) : DerpDbContext(options)
{
    public const string Schema = "sales";
    protected override string? DefaultSchema => Schema;
    public DbSet<SalesOrder> SalesOrders => Set<SalesOrder>();
    public DbSet<SalesOrderLine> SalesOrderLines => Set<SalesOrderLine>();
    public DbSet<OrderOperation> Operations => Set<OrderOperation>();
    public DbSet<SalesLineSchedule> LineSchedules => Set<SalesLineSchedule>();
    public DbSet<Shipment> Shipments => Set<Shipment>();
    public DbSet<ShipmentLine> ShipmentLines => Set<ShipmentLine>();
    internal bool Fulfillment { get; set; }

    protected override void ConfigureModel(ModelBuilder modelBuilder)
    {
        foreach (var (type, schema, table) in new[]
        {
            (typeof(LocationReference), "locations", "locations"), (typeof(MovementReference), "stock", "movements")
        })
        {
            var b = modelBuilder.Entity(type);
            b.ToTable(table, schema, t => t.ExcludeFromMigrations());
            b.HasKey("Id"); b.Property<Guid>("Id").HasColumnName("id").ValueGeneratedNever();
        }
        var operations = modelBuilder.Entity<OrderOperation>();
        operations.ToTable("order_operations");
        SalesColumns.Configure(operations);
        operations.Property(e => e.Operation).HasMaxLength(80);
        operations.Property(e => e.Actor).HasMaxLength(200);
        operations.Property(e => e.TraceJson).HasColumnType("jsonb");
        operations.Property(e => e.EvidenceJson).HasColumnType("jsonb");
        modelBuilder.HasSequence<long>("order_operation_seq", Schema);
        operations.Property(e => e.Sequence).HasDefaultValueSql("nextval('sales.order_operation_seq')");
        operations.HasIndex(e => e.Sequence).IsUnique();
        operations.HasOne<SalesOrder>().WithMany().HasForeignKey(e => e.SalesOrderId).OnDelete(DeleteBehavior.Restrict);
        operations.HasIndex(e => new { e.SalesOrderId, e.At });
        // Explicit names for workflow metadata, matching the rest of the Sales schema.
        foreach (var property in operations.Metadata.GetProperties())
            property.SetColumnName(string.Concat(property.Name.Select((c, i) => char.IsUpper(c) && i > 0 ? "_" + char.ToLowerInvariant(c) : char.ToLowerInvariant(c).ToString())));

        modelBuilder.HasSequence<long>("sales_order_number_seq", Schema).StartsAt(1);

        // Key-only mappings establish real cross-schema FKs without owning master tables
        // or taking dependencies on the Customers/Inventory implementation assemblies.
        modelBuilder.Entity<CustomerReference>(builder =>
        {
            builder.ToTable("customers", "customers", table => table.ExcludeFromMigrations());
            builder.HasKey(e => e.Id);
            builder.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
        });
        modelBuilder.Entity<ItemReference>(builder =>
        {
            builder.ToTable("items", "inventory", table => table.ExcludeFromMigrations());
            builder.HasKey(e => e.Id);
            builder.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
        });
    }
    public override int SaveChanges(bool acceptAllChangesOnSuccess) =>
        SaveChangesAsync(acceptAllChangesOnSuccess).GetAwaiter().GetResult();

    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        ChangeTracker.DetectChanges();
        var fulfillment = ChangeTracker.Entries().Where(e => e.Entity is Shipment or ShipmentLine or SalesLineSchedule
            && e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted).ToArray();
        if (fulfillment.Any(e => !Fulfillment || (e.Entity is Shipment or ShipmentLine && e.State != EntityState.Added)))
            throw new InvalidOperationException("Post through SalesAccounting; shipments are immutable.");
        foreach (var shipment in ChangeTracker.Entries<Shipment>().Where(e => e.State == EntityState.Added))
            if (shipment.Entity.Lines.Count == 0) throw new InvalidOperationException("A shipment needs lines.");
        if (ChangeTracker.Entries<OrderOperation>().Any(e => e.State is EntityState.Modified or EntityState.Deleted))
            throw new InvalidOperationException("Operation history is immutable.");
        var changed = ChangeTracker.Entries().Where(e => e.Entity is SalesOrder or SalesOrderLine
            && e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted).ToList();
        foreach (var line in changed.Where(e => e.Entity is SalesOrderLine && e.State == EntityState.Modified).Select(e => (SalesOrderLine)e.Entity))
        {
            var storedLine = await SalesOrderLines.AsNoTracking().SingleAsync(l => l.Id == line.Id, cancellationToken);
            if (storedLine.SalesOrderId != line.SalesOrderId || storedLine.ItemId != line.ItemId || storedLine.LineNumber != line.LineNumber)
                throw new InvalidOperationException("Order-line ownership, item and numbering cannot be changed.");
        }
        var ids = changed.Select(e => e.Entity is SalesOrder o ? o.Id : ((SalesOrderLine)e.Entity).SalesOrderId).Distinct();
        foreach (var id in ids)
        {
            var stored = await SalesOrders.AsNoTracking().SingleOrDefaultAsync(o => o.Id == id, cancellationToken);
            if (stored is null) continue;
            var order = SalesOrders.Local.SingleOrDefault(o => o.Id == id)
                ?? await SalesOrders.SingleAsync(o => o.Id == id, cancellationToken);
            var entry = Entry(order);
            var validTransition = stored.Status == order.Status || (stored.Status, order.Status) switch
            {
                (OrderStatus.Draft, OrderStatus.Accepted or OrderStatus.Rejected or OrderStatus.Cancelled) => true,
                (OrderStatus.Rejected, OrderStatus.Draft or OrderStatus.Cancelled) => true,
                (OrderStatus.Accepted, OrderStatus.Closed or OrderStatus.Cancelled) => true,
                _ => false
            };
            if (!validTransition) throw new InvalidOperationException("Invalid order lifecycle transition.");
            if (stored.Status != OrderStatus.Draft)
            {
                if (entry.State == EntityState.Deleted || changed.Any(e => e.Entity is SalesOrderLine l && l.SalesOrderId == id)
                    || entry.Properties.Any(p => p.IsModified && p.Metadata.Name is not (nameof(SalesOrder.Status)
                        or nameof(SalesOrder.Version) or nameof(SalesOrder.ModifiedAt) or nameof(SalesOrder.ModifiedBy))))
                    throw new InvalidOperationException("Accepted and historical order content is immutable; revise rejected orders first.");
            }
            if (entry.State != EntityState.Deleted && changed.Any(e => e.Entity is SalesOrderLine l && l.SalesOrderId == id))
            {
                if (entry.Property(o => o.Version).OriginalValue != stored.Version)
                    throw new DbUpdateConcurrencyException("Order changed; reload before editing lines.");
                order.Version = Guid.NewGuid();
                entry.Property(o => o.Version).IsModified = true;
            }
        }
        return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }
}

internal sealed class CustomerReference { public Guid Id { get; set; } }
internal sealed class ItemReference { public Guid Id { get; set; } }
