using DERP.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DERP.Planning;

public sealed class PlanningDbContext(DbContextOptions<PlanningDbContext> options) : DerpDbContext(options)
{
    public const string Schema = "planning";
    protected override string? DefaultSchema => Schema;
    public DbSet<PurchaseProposal> Proposals => Set<PurchaseProposal>();
    public DbSet<ProposalAllocation> Allocations => Set<ProposalAllocation>();
    public DbSet<ProposalOperation> Operations => Set<ProposalOperation>();
    public DbSet<ProposalStockChangeNotice> StockChanges => Set<ProposalStockChangeNotice>();
    internal DbSet<ProposalScope> Scopes => Set<ProposalScope>();
    internal bool Workflow { get; set; }

    protected override void ConfigureModel(ModelBuilder model)
    {
        model.HasSequence<long>("operation_seq", Schema);
        var p = model.Entity<PurchaseProposal>();
        p.Ignore(e => e.Remaining);
        p.ToTable("purchase_proposals", t => t.HasCheckConstraint("ck_proposal_quantity",
            "quantity > 0 AND quantity <> 'NaN'::numeric AND converted_quantity >= 0 AND converted_quantity <= quantity"));
        p.Property(e => e.Quantity).HasPrecision(19, 4);
        p.Property(e => e.ConvertedQuantity).HasPrecision(19, 4);
        p.HasIndex(e => new { e.ItemId, e.WarehouseId, e.Superseded });
        p.Property(e => e.CoverageJson).HasColumnType("jsonb");
        p.Property(e => e.EvidenceJson).HasColumnType("jsonb");
        p.HasOne<ProposalOperation>().WithMany().HasForeignKey(e => e.RefreshId).OnDelete(DeleteBehavior.Restrict);
        p.HasOne<ProposalOperation>().WithMany().HasForeignKey(e => e.SupersededById).OnDelete(DeleteBehavior.Restrict);
        var a = model.Entity<ProposalAllocation>();
        a.ToTable("proposal_allocations", t => t.HasCheckConstraint("ck_allocation_quantity", "quantity > 0 AND quantity <> 'NaN'::numeric"));
        a.Property(e => e.Quantity).HasPrecision(19, 4);
        a.Property(e => e.CoverageJson).HasColumnType("jsonb");
        a.HasOne<PurchaseProposal>().WithMany().HasForeignKey(e => e.ProposalId).OnDelete(DeleteBehavior.Restrict);
        a.HasOne<ProposalOperation>().WithMany().HasForeignKey(e => e.CommandId).OnDelete(DeleteBehavior.Restrict);
        a.HasIndex(e => new { e.ProposalId, e.CommandId }).IsUnique();
        var o = model.Entity<ProposalOperation>();
        o.ToTable("proposal_operations");
        o.Property(e => e.Sequence).HasDefaultValueSql("nextval('planning.operation_seq')");
        o.HasIndex(e => e.Sequence).IsUnique();
        o.HasIndex(e => new { e.ItemId, e.WarehouseId, e.Sequence });
        o.Property(e => e.Actor).HasMaxLength(200);
        o.Property(e => e.Operation).HasMaxLength(80);
        o.Property(e => e.ResultJson).HasColumnType("jsonb");
        o.Property(e => e.EvidenceJson).HasColumnType("jsonb");
        var s = model.Entity<ProposalScope>();
        s.ToTable("proposal_scopes", t => t.HasCheckConstraint("ck_proposal_scope_observation", "(last_refresh_id IS NULL) = (last_observed_snapshot IS NULL)"));
        s.HasIndex(e => new { e.ItemId, e.WarehouseId }).IsUnique();
        s.HasOne<ProposalOperation>().WithMany().HasForeignKey(e => e.LastRefreshId).OnDelete(DeleteBehavior.Restrict);
        var notice = model.Entity<ProposalStockChangeNotice>();
        notice.ToTable("stock_change_notices", t => t.HasCheckConstraint("ck_stock_notice_observation", "(observed_by_refresh_id IS NULL) = (observed_at IS NULL)"));
        notice.Property(n => n.SubscriptionKey).HasMaxLength(200); notice.Property(n => n.EventType).HasMaxLength(200); notice.Property(n => n.RecordedBy).HasMaxLength(200);
        notice.HasIndex(n => new { n.ScopeId, n.EventId, n.SubscriptionKey }).IsUnique();
        notice.HasIndex(n => new { n.ItemId, n.WarehouseId, n.RecordedAt, n.Id });
        notice.HasOne<ProposalScope>().WithMany().HasForeignKey(n => n.ScopeId).OnDelete(DeleteBehavior.Restrict);
        notice.HasOne<ProposalOperation>().WithMany().HasForeignKey(n => n.ObservedByRefreshId).OnDelete(DeleteBehavior.Restrict);
        Reference<ItemReference>(model, "inventory", "items");
        Reference<WarehouseReference>(model, "warehouses", "warehouses");
        Reference<OrderReference>(model, "purchasing", "purchase_orders");
        Reference<LineReference>(model, "purchasing", "purchase_order_lines");
        p.HasOne<ItemReference>().WithMany().HasForeignKey(e => e.ItemId).OnDelete(DeleteBehavior.Restrict);
        p.HasOne<WarehouseReference>().WithMany().HasForeignKey(e => e.WarehouseId).OnDelete(DeleteBehavior.Restrict);
        o.HasOne<ItemReference>().WithMany().HasForeignKey(e => e.ItemId).OnDelete(DeleteBehavior.Restrict);
        o.HasOne<WarehouseReference>().WithMany().HasForeignKey(e => e.WarehouseId).OnDelete(DeleteBehavior.Restrict);
        s.HasOne<ItemReference>().WithMany().HasForeignKey(e => e.ItemId).OnDelete(DeleteBehavior.Restrict);
        s.HasOne<WarehouseReference>().WithMany().HasForeignKey(e => e.WarehouseId).OnDelete(DeleteBehavior.Restrict);
        a.HasOne<OrderReference>().WithMany().HasForeignKey(e => e.PurchaseOrderId).OnDelete(DeleteBehavior.Restrict);
        a.HasOne<LineReference>().WithMany().HasForeignKey(e => e.PurchaseOrderLineId).OnDelete(DeleteBehavior.Restrict);
        foreach (var type in model.Model.GetEntityTypes())
        {
            var b = model.Entity(type.ClrType);
            b.HasKey("Id"); b.Property<Guid>("Id").ValueGeneratedNever();
            foreach (var prop in type.GetProperties())
                prop.SetColumnName(string.Concat(prop.Name.Select((c, i) => char.IsUpper(c) && i > 0 ? "_" + char.ToLowerInvariant(c) : char.ToLowerInvariant(c).ToString())));
        }
    }
    private static void Reference<T>(ModelBuilder model, string schema, string table) where T : class =>
        model.Entity<T>().ToTable(table, schema, t => t.ExcludeFromMigrations());

    public override int SaveChanges(bool acceptAllChangesOnSuccess) => SaveChangesAsync(acceptAllChangesOnSuccess).GetAwaiter().GetResult();
    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        ChangeTracker.DetectChanges();
        var changes = ChangeTracker.Entries().Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted).ToArray();
        if (!Workflow && changes.Length > 0) throw new InvalidOperationException("Use purchase proposal operations.");
        if (changes.Any(e => e.State == EntityState.Deleted || (e.Entity is ProposalOperation or ProposalAllocation or ProposalStockChangeNotice && e.State == EntityState.Modified)))
            throw new InvalidOperationException("Proposal history and allocations are retained and immutable.");
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }
    private sealed class ItemReference { public Guid Id { get; set; } }
    private sealed class WarehouseReference { public Guid Id { get; set; } }
    private sealed class OrderReference { public Guid Id { get; set; } }
    private sealed class LineReference { public Guid Id { get; set; } }
}
