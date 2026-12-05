using System.Text.RegularExpressions;
using DERP.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DERP.WarehouseManagement;

public sealed class WarehouseManagementDbContext(DbContextOptions<WarehouseManagementDbContext> options) : DerpDbContext(options)
{
    public const string Schema = "wms";
    protected override string? DefaultSchema => Schema;
    internal bool Posting { get; set; }
    public DbSet<OutboundShipment> Shipments => Set<OutboundShipment>();
    public DbSet<OutboundLine> Lines => Set<OutboundLine>();
    public DbSet<PickTicket> PickTickets => Set<PickTicket>();
    public DbSet<PickConfirmation> PickConfirmations => Set<PickConfirmation>();
    public DbSet<Carton> Cartons => Set<Carton>();
    public DbSet<WarehouseCommand> Commands => Set<WarehouseCommand>();

    protected override void ConfigureModel(ModelBuilder model)
    {
        model.HasSequence<long>("outbound_number_seq", Schema);
        model.HasSequence<long>("pick_number_seq", Schema);
        var shipment = Configure<OutboundShipment>(model, "outbound_shipments");
        shipment.Property(s => s.Number).HasMaxLength(50).HasSentinel("").HasDefaultValueSql("\u0027OUT\u0027 || nextval(\u0027wms.outbound_number_seq\u0027)::text");
        shipment.HasIndex(s => s.Number).IsUnique();
        shipment.ToTable("outbound_shipments", t => t.HasCheckConstraint("ck_outbound_status", "status BETWEEN 0 AND 5 AND (status <> 4 OR dispatch_id IS NOT NULL)"));
        shipment.HasMany(s => s.Lines).WithOne().HasForeignKey(l => l.ShipmentId).OnDelete(DeleteBehavior.Restrict);
        shipment.HasMany(s => s.Cartons).WithOne().HasForeignKey(c => c.ShipmentId).OnDelete(DeleteBehavior.Restrict);
        shipment.Navigation(s => s.Lines).UsePropertyAccessMode(PropertyAccessMode.Field);
        shipment.Navigation(s => s.Cartons).UsePropertyAccessMode(PropertyAccessMode.Field);
        shipment.HasIndex(s => new { s.WarehouseId, s.Status });
        var line = Configure<OutboundLine>(model, "outbound_lines");
        line.ToTable("outbound_lines", t => t.HasCheckConstraint("ck_outbound_quantities",
            "planned > 0 AND planned <> 'NaN'::numeric AND picked >= 0 AND shorted >= 0 AND picked + shorted <= planned"));
        foreach (var property in new[] { nameof(OutboundLine.Planned), nameof(OutboundLine.Picked), nameof(OutboundLine.Shorted) })
            line.Property(property).HasPrecision(19, 4);
        line.HasIndex(l => new { l.ShipmentId, l.OrderLineId, l.SourceBinId }).IsUnique();
        var ticket = Configure<PickTicket>(model, "pick_tickets");
        ticket.Property(t => t.Number).HasMaxLength(50).HasSentinel("").HasDefaultValueSql("\u0027PICK\u0027 || nextval(\u0027wms.pick_number_seq\u0027)::text");
        ticket.HasIndex(t => t.Number).IsUnique();
        ticket.HasOne<OutboundShipment>().WithOne().HasForeignKey<PickTicket>(t => t.ShipmentId).OnDelete(DeleteBehavior.Restrict);
        ticket.Property(t => t.AssignedTo).HasMaxLength(200);
        ticket.ToTable("pick_tickets", t => t.HasCheckConstraint("ck_pick_status", "status BETWEEN 0 AND 4"));
        var confirmation = Configure<PickConfirmation>(model, "pick_confirmations");
        confirmation.HasOne<PickTicket>().WithMany().HasForeignKey(c => c.TicketId).OnDelete(DeleteBehavior.Restrict);
        confirmation.HasOne<OutboundLine>().WithMany().HasForeignKey(c => c.LineId).OnDelete(DeleteBehavior.Restrict);
        confirmation.Property(c => c.Quantity).HasPrecision(19, 4);
        confirmation.Property(c => c.Reason).HasMaxLength(500);
        confirmation.ToTable("pick_confirmations", t => t.HasCheckConstraint("ck_pick_confirmation",
            "quantity > 0 AND quantity <> 'NaN'::numeric AND kind BETWEEN 0 AND 2 AND ((kind=2 AND movement_id IS NULL AND result_grant_id IS NULL) OR (kind<>2 AND movement_id IS NOT NULL AND result_grant_id IS NOT NULL))"));
        var carton = Configure<Carton>(model, "cartons");
        carton.Property(c => c.Label).HasMaxLength(100);
        carton.HasIndex(c => new { c.ShipmentId, c.Label }).IsUnique();
        carton.HasMany(c => c.Contents).WithOne().HasForeignKey(c => c.CartonId).OnDelete(DeleteBehavior.Cascade);
        carton.Navigation(c => c.Contents).UsePropertyAccessMode(PropertyAccessMode.Field);
        var content = Configure<CartonContent>(model, "carton_contents");
        content.HasOne<OutboundLine>().WithMany().HasForeignKey(c => c.LineId).OnDelete(DeleteBehavior.Restrict);
        content.HasIndex(c => new { c.CartonId, c.LineId }).IsUnique();
        content.Property(c => c.Quantity).HasPrecision(19, 4);
        content.ToTable("carton_contents", t => t.HasCheckConstraint("ck_carton_quantity", "quantity > 0 AND quantity <> 'NaN'::numeric"));
        var command = Configure<WarehouseCommand>(model, "commands");
        command.Property(c => c.Operation).HasMaxLength(100);
        command.Property(c => c.Actor).HasMaxLength(200);
        command.Property(c => c.ResultJson).HasColumnType("jsonb");
        command.HasIndex(c => c.ResourceId);
    }

    private static EntityTypeBuilder<T> Configure<T>(ModelBuilder model, string table) where T : Entity<Guid>
    {
        var b = model.Entity<T>(); b.ToTable(table); b.HasKey(e => e.Id);
        b.Property(e => e.Id).ValueGeneratedNever();
        foreach (var property in b.Metadata.GetProperties())
            b.Property(property.Name).HasColumnName(Regex.Replace(property.Name, "([a-z0-9])([A-Z])", "$1_$2").ToLowerInvariant());
        return b;
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    { Validate(); return base.SaveChanges(acceptAllChangesOnSuccess); }
    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    { Validate(); return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken); }
    private void Validate()
    {
        ChangeTracker.DetectChanges();
        var changes = ChangeTracker.Entries().Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted).ToArray();
        if (changes.Length > 0 && (!Posting || Database.CurrentTransaction is null))
            throw new InvalidOperationException("Use the authorized warehouse execution boundary.");
        if (changes.Any(e => e.Entity is WarehouseCommand or PickConfirmation && e.State != EntityState.Added)
            || changes.Any(e => e.State == EntityState.Deleted && e.Entity is not CartonContent))
            throw new InvalidOperationException("Warehouse documents and confirmation history are retained.");
    }
}
