using DERP.Data;
using Microsoft.EntityFrameworkCore;

namespace DERP.Purchasing;

public sealed class PurchasingDbContext(DbContextOptions<PurchasingDbContext> options) : DerpDbContext(options)
{
    public const string Schema = "purchasing";
    protected override string? DefaultSchema => Schema;
    public DbSet<PurchaseOrder> PurchaseOrders => Set<PurchaseOrder>();
    public DbSet<PurchaseOrderLine> PurchaseOrderLines => Set<PurchaseOrderLine>();
    public DbSet<PurchaseReceipt> Receipts => Set<PurchaseReceipt>();
    public DbSet<PurchaseReceiptLine> ReceiptLines => Set<PurchaseReceiptLine>();
    public DbSet<PurchaseReceiptBin> ReceiptBins => Set<PurchaseReceiptBin>();
    public DbSet<PurchaseOperation> Operations => Set<PurchaseOperation>();
    internal bool Receiving { get; set; }
    internal bool Planning { get; set; }
    public DbSet<PurchaseLineSchedule> LineSchedules => Set<PurchaseLineSchedule>();
    public DbSet<SupplierItem> SupplierItems => Set<SupplierItem>();

    protected override void ConfigureModel(ModelBuilder modelBuilder)
    {
        modelBuilder.HasSequence<long>("purchase_order_number_seq", Schema).StartsAt(1);
        modelBuilder.HasSequence<long>("purchase_receipt_number_seq", Schema);
        modelBuilder.HasSequence<long>("purchase_operation_seq", Schema);
        Reference<JournalReference>(modelBuilder, "gl", "journal_entries");
        Reference<WarehouseReference>(modelBuilder, "warehouse", "warehouses");
        Reference<MovementReference>(modelBuilder, "stock", "movements");

        // Key-only mappings establish real cross-schema FKs without owning master tables
        // or taking dependencies on the Vendors/Inventory implementation assemblies.
        modelBuilder.Entity<VendorReference>(builder =>
        {
            builder.ToTable("vendors", "vendors", table => table.ExcludeFromMigrations());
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
    private static void Reference<T>(ModelBuilder model, string schema, string table) where T : class
    {
        var b = model.Entity<T>();
        b.ToTable(table, schema, t => t.ExcludeFromMigrations());
        b.HasKey("Id"); b.Property<Guid>("Id").HasColumnName("id").ValueGeneratedNever();
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess) =>
        SaveChangesAsync(acceptAllChangesOnSuccess).GetAwaiter().GetResult();

    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        ChangeTracker.DetectChanges();
        if (!Planning && ChangeTracker.Entries().Any(e => e.Entity is PurchaseLineSchedule or SupplierItem
            && e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted))
            throw new InvalidOperationException("Change planning inputs through PurchasingAccounting.");
        if (ChangeTracker.Entries<PurchaseOperation>().Any(e => e.State is EntityState.Modified or EntityState.Deleted))
            throw new InvalidOperationException("Operation history is immutable.");
        if (!Receiving && ChangeTracker.Entries().Any(e => e.Entity is PurchaseReceipt or PurchaseReceiptLine or PurchaseReceiptBin && e.State == EntityState.Added))
            throw new InvalidOperationException("Receive through PurchasingAccounting.");
        if (ChangeTracker.Entries().Any(e => e.Entity is PurchaseReceipt or PurchaseReceiptLine or PurchaseReceiptBin
            && (e.State is EntityState.Modified or EntityState.Deleted)))
            throw new InvalidOperationException("Posted purchase receipts are immutable.");
        foreach (var receipt in ChangeTracker.Entries<PurchaseReceipt>().Where(e => e.State == EntityState.Added).Select(e => e.Entity))
            if (receipt.Lines.Count == 0 || receipt.Total <= 0 || receipt.Lines.Sum(l => l.Amount) != receipt.Total
                || receipt.Lines.Any(l => l.Bins.Count == 0 || l.Bins.Sum(b => b.Quantity) != l.Quantity))
                throw new InvalidOperationException("Receipt must contain complete lines and a positive total.");
        var changed = ChangeTracker.Entries().Where(e => e.Entity is PurchaseOrder or PurchaseOrderLine
            && e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted).ToList();
        foreach (var line in changed.Where(e => e.Entity is PurchaseOrderLine && e.State == EntityState.Modified).Select(e => (PurchaseOrderLine)e.Entity))
        {
            var storedLine = await PurchaseOrderLines.AsNoTracking().SingleAsync(l => l.Id == line.Id, cancellationToken);
            if (storedLine.PurchaseOrderId != line.PurchaseOrderId || storedLine.ItemId != line.ItemId || storedLine.LineNumber != line.LineNumber)
                throw new InvalidOperationException("Order-line ownership, item and numbering cannot be changed.");
        }
        var ids = changed.Select(e => e.Entity is PurchaseOrder o ? o.Id : ((PurchaseOrderLine)e.Entity).PurchaseOrderId).Distinct();
        foreach (var id in ids)
        {
            var stored = await PurchaseOrders.AsNoTracking().SingleOrDefaultAsync(o => o.Id == id, cancellationToken);
            if (stored is null) continue;
            var order = PurchaseOrders.Local.SingleOrDefault(o => o.Id == id)
                ?? await PurchaseOrders.SingleAsync(o => o.Id == id, cancellationToken);
            var entry = Entry(order);
            var validTransition = stored.Status == order.Status || (stored.Status, order.Status) switch
            {
                (PurchaseOrderStatus.Draft, PurchaseOrderStatus.PendingApproval or PurchaseOrderStatus.Cancelled) => true,
                (PurchaseOrderStatus.PendingApproval, PurchaseOrderStatus.Accepted or PurchaseOrderStatus.Rejected or PurchaseOrderStatus.Draft or PurchaseOrderStatus.Cancelled) => true,
                (PurchaseOrderStatus.Rejected, PurchaseOrderStatus.Draft or PurchaseOrderStatus.Cancelled) => true,
                (PurchaseOrderStatus.Accepted, PurchaseOrderStatus.Closed or PurchaseOrderStatus.Cancelled) => true,
                _ => false
            };
            if (!validTransition) throw new InvalidOperationException("Invalid order lifecycle transition.");
            if (stored.Status != PurchaseOrderStatus.Draft)
            {
                if (entry.State == EntityState.Deleted || changed.Any(e => e.Entity is PurchaseOrderLine l && l.PurchaseOrderId == id)
                    || entry.Properties.Any(p => p.IsModified && p.Metadata.Name is not (nameof(PurchaseOrder.Status)
                        or nameof(PurchaseOrder.Version) or nameof(PurchaseOrder.ModifiedAt) or nameof(PurchaseOrder.ModifiedBy))))
                    throw new InvalidOperationException("Accepted and historical order content is immutable; revise rejected orders first.");
            }
            if (entry.State != EntityState.Deleted && changed.Any(e => e.Entity is PurchaseOrderLine l && l.PurchaseOrderId == id))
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

internal sealed class VendorReference { public Guid Id { get; set; } }
internal sealed class ItemReference { public Guid Id { get; set; } }
