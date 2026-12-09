using DERP.Data;
using Microsoft.EntityFrameworkCore;

namespace DERP.EventManagement;

/// <summary>Read model and deployment schema. Runtime mutations use fenced transaction-aware application boundaries.</summary>
public sealed class EventDbContext(DbContextOptions<EventDbContext> options) : DerpDbContext(options)
{
    public const string Schema = "events";
    protected override string? DefaultSchema => Schema;
    public DbSet<EventMessage> Events => Set<EventMessage>();
    public DbSet<EventSubscription> Subscriptions => Set<EventSubscription>();
    public DbSet<EventDelivery> Deliveries => Set<EventDelivery>();
    public DbSet<EventDeliveryAttempt> Attempts => Set<EventDeliveryAttempt>();
    public DbSet<EventEntityLink> EntityReferences => Set<EventEntityLink>();
    public DbSet<EventOperation> Operations => Set<EventOperation>();
    public DbSet<EventRegistryState> RegistryState => Set<EventRegistryState>();

    protected override void ConfigureModel(ModelBuilder model)
    {
        var e = model.Entity<EventMessage>();
        e.ToTable("event", t =>
        {
            t.HasCheckConstraint("ck_event_envelope", "(jsonb_typeof(envelope) = 'object' AND envelope->>'specversion' = '1.0' AND envelope->>'id' = cloud_event_id AND envelope->>'source' = source AND envelope->>'type' = type AND cloud_event_id = id::text AND (envelope->>'time')::timestamptz = occurred_at AND envelope->>'scopeid' = scope_id AND (envelope->>'correlationid')::uuid = correlation_id AND ((envelope->>'causationid')::uuid IS NOT DISTINCT FROM causation_id) AND (envelope->>'subject' IS NOT DISTINCT FROM subject) AND length(envelope->>'actor') BETWEEN 1 AND 200 AND envelope->>'datacontenttype' = 'application/json' AND envelope->'data' <> 'null'::jsonb AND octet_length(envelope::text) <= 524288) IS TRUE");
            t.HasCheckConstraint("ck_event_scope", "length(scope_id) BETWEEN 1 AND 120");
        });
        e.HasKey(x => x.Id); e.Property(x => x.Id).ValueGeneratedNever();
        e.Property(x => x.CloudEventId).HasMaxLength(200); e.Property(x => x.Source).HasMaxLength(500);
        e.Property(x => x.Type).HasMaxLength(200); e.Property(x => x.Subject).HasMaxLength(500);
        e.Property(x => x.ScopeId).HasMaxLength(120); e.Property(x => x.Envelope).HasColumnType("jsonb");
        e.Property(x => x.PublishedAt).HasDefaultValueSql("clock_timestamp()");
        e.Property(x => x.PublishedTransaction).HasColumnType("xid8").HasDefaultValueSql("pg_current_xact_id()");
        e.HasIndex(x => new { x.Source, x.CloudEventId }).IsUnique();
        e.HasIndex(x => new { x.ScopeId, x.PublishedAt, x.Id });
        e.HasIndex(x => new { x.ScopeId, x.Type, x.PublishedAt, x.Id });
        e.HasIndex(x => new { x.ScopeId, x.CorrelationId });
        e.HasIndex(x => new { x.ScopeId, x.CausationId });

        var s = model.Entity<EventSubscription>();
        s.ToTable("subscription", t => t.HasCheckConstraint("ck_subscription_policy", "max_attempts BETWEEN 1 AND 100 AND lease_seconds BETWEEN 1 AND 3600"));
        s.HasKey(x => x.Id); s.Property(x => x.Id).ValueGeneratedNever();
        s.Property(x => x.SubscriptionKey).HasMaxLength(200); s.Property(x => x.EventType).HasMaxLength(200);
        s.Property(x => x.ConsumerModule).HasMaxLength(200); s.Property(x => x.Enabled).HasDefaultValue(true);
        s.Property(x => x.CreatedAt).HasDefaultValueSql("clock_timestamp()"); s.Property(x => x.UpdatedAt).HasDefaultValueSql("clock_timestamp()");
        s.Property(x => x.Revision).HasDefaultValueSql("gen_random_uuid()");
        s.HasIndex(x => x.SubscriptionKey).IsUnique(); s.HasIndex(x => new { x.EventType, x.Registered });

        var d = model.Entity<EventDelivery>();
        d.ToTable("delivery", t =>
        {
            t.HasCheckConstraint("ck_delivery_status", "status IN ('pending','retrying','processing','completed','dead-letter')");
            t.HasCheckConstraint("ck_delivery_attempts", "attempt_count >= 0 AND attempt_limit > 0 AND attempt_count <= attempt_limit AND (status NOT IN ('pending','retrying') OR attempt_count < attempt_limit)");
            t.HasCheckConstraint("ck_delivery_lease", "(status = 'processing' AND lease_owner IS NOT NULL AND lease_token IS NOT NULL AND lease_expires_at IS NOT NULL) OR (status <> 'processing' AND lease_owner IS NULL AND lease_token IS NULL AND lease_expires_at IS NULL)");
            t.HasCheckConstraint("ck_delivery_completion", "(status = 'completed') = (completed_at IS NOT NULL)");
        });
        d.HasKey(x => x.Id); d.Property(x => x.Id).HasDefaultValueSql("gen_random_uuid()");
        d.Property(x => x.Status).HasMaxLength(30).HasDefaultValue("pending"); d.Property(x => x.LeaseOwner).HasMaxLength(200);
        d.Property(x => x.LastError).HasMaxLength(500); d.Property(x => x.CreatedAt).HasDefaultValueSql("clock_timestamp()");
        d.Property(x => x.AvailableAt).HasDefaultValueSql("clock_timestamp()"); d.Property(x => x.Revision).HasDefaultValueSql("gen_random_uuid()");
        d.HasOne<EventMessage>().WithMany().HasForeignKey(x => x.EventId).OnDelete(DeleteBehavior.Restrict);
        d.HasOne<EventSubscription>().WithMany().HasForeignKey(x => x.SubscriptionId).OnDelete(DeleteBehavior.Restrict);
        d.HasIndex(x => new { x.EventId, x.SubscriptionId }).IsUnique();
        d.HasIndex(x => new { x.AvailableAt, x.Id }).HasFilter("status IN ('pending','retrying')");
        d.HasIndex(x => x.LeaseExpiresAt).HasFilter("status = 'processing'");
        d.HasIndex(x => new { x.SubscriptionId, x.Status, x.CreatedAt });

        var a = model.Entity<EventDeliveryAttempt>();
        a.ToTable("delivery_attempt", t =>
        {
            t.HasCheckConstraint("ck_attempt_number", "attempt_number > 0");
            t.HasCheckConstraint("ck_attempt_outcome", "outcome IN ('processing','completed','failed','abandoned','cancelled') AND ((outcome = 'processing') = (completed_at IS NULL))");
        });
        a.HasKey(x => x.Id); a.Property(x => x.Id).HasDefaultValueSql("gen_random_uuid()");
        a.Property(x => x.WorkerId).HasMaxLength(200); a.Property(x => x.Outcome).HasMaxLength(30).HasDefaultValue("processing");
        a.Property(x => x.StartedAt).HasDefaultValueSql("clock_timestamp()"); a.Property(x => x.ErrorType).HasMaxLength(120); a.Property(x => x.ErrorMessage).HasMaxLength(500);
        a.HasOne<EventDelivery>().WithMany().HasForeignKey(x => x.DeliveryId).OnDelete(DeleteBehavior.Restrict);
        a.HasIndex(x => new { x.DeliveryId, x.AttemptNumber }).IsUnique();

        var r = model.Entity<EventEntityLink>();
        r.ToTable("entity_reference"); r.HasKey(x => new { x.EventId, x.EntityType, x.EntityId });
        r.Property(x => x.EntityType).HasMaxLength(120);
        r.HasOne<EventMessage>().WithMany().HasForeignKey(x => x.EventId).OnDelete(DeleteBehavior.Restrict);
        r.HasIndex(x => new { x.EntityType, x.EntityId, x.EventId });

        var o = model.Entity<EventOperation>();
        o.ToTable("operation"); o.HasKey(x => x.Id); o.Property(x => x.Id).ValueGeneratedNever();
        o.Property(x => x.ScopeId).HasMaxLength(120); o.Property(x => x.Operation).HasMaxLength(80);
        o.Property(x => x.Actor).HasMaxLength(200); o.Property(x => x.Reason).HasMaxLength(500); o.Property(x => x.RequestHash).HasMaxLength(64);
        o.Property(x => x.ResultJson).HasColumnType("jsonb"); o.Property(x => x.CreatedAt).HasDefaultValueSql("clock_timestamp()");
        var state = model.Entity<EventRegistryState>();
        state.ToTable("registry_state", t => t.HasCheckConstraint("ck_registry_singleton", "id = 1 AND manifest_version > 0"));
        state.HasKey(x => x.Id); state.Property(x => x.Id).ValueGeneratedNever(); state.Property(x => x.Fingerprint).HasMaxLength(64);
        state.Property(x => x.UpdatedAt).HasDefaultValueSql("clock_timestamp()");

        foreach (var type in model.Model.GetEntityTypes())
        foreach (var property in type.GetProperties())
            property.SetColumnName(string.Concat(property.Name.Select((c, i) => char.IsUpper(c) && i > 0 ? "_" + char.ToLowerInvariant(c) : char.ToLowerInvariant(c).ToString())));
    }
    public override int SaveChanges(bool acceptAllChangesOnSuccess) => throw new InvalidOperationException("Use Event Management application operations.");
    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default) =>
        throw new InvalidOperationException("Use Event Management application operations.");
}
