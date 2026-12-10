using DERP.Data;
using Microsoft.EntityFrameworkCore;

namespace DERP.RuntimeManagement;

public sealed class RuntimeInstance
{
    public string InstanceId { get; set; } = "";
    public string HostName { get; set; } = "";
    public string ApplicationVersion { get; set; } = "";
    public string[] ActiveRoles { get; set; } = [];
    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset LastHeartbeatAt { get; set; }
}

/// <summary>Heartbeat read model and deployment schema, not service discovery or execution ownership.</summary>
public sealed class RuntimeDbContext(DbContextOptions<RuntimeDbContext> options) : DerpDbContext(options)
{
    public const string Schema = "runtime";
    protected override string? DefaultSchema => Schema;
    public DbSet<RuntimeInstance> Instances => Set<RuntimeInstance>();
    protected override void ConfigureModel(ModelBuilder model)
    {
        var instance = model.Entity<RuntimeInstance>();
        instance.ToTable("instances", table =>
        {
            table.HasCheckConstraint("ck_instance_identity", "length(instance_id) BETWEEN 1 AND 200 AND length(host_name) BETWEEN 1 AND 200 AND length(application_version) BETWEEN 1 AND 200");
            table.HasCheckConstraint("ck_instance_roles", "cardinality(active_roles) BETWEEN 1 AND 4 AND array_position(active_roles, NULL) IS NULL AND active_roles <@ ARRAY['ui','api','scheduler','events']::text[]");
            table.HasCheckConstraint("ck_instance_heartbeat", "last_heartbeat_at >= started_at");
        });
        instance.HasKey(i => i.InstanceId);
        instance.Property(i => i.InstanceId).HasMaxLength(200);
        instance.Property(i => i.HostName).HasMaxLength(200);
        instance.Property(i => i.ApplicationVersion).HasMaxLength(200);
        instance.Property(i => i.ActiveRoles).HasColumnType("text[]");
        instance.HasIndex(i => i.LastHeartbeatAt);
        foreach (var property in instance.Metadata.GetProperties())
            property.SetColumnName(string.Concat(property.Name.Select((c, i) =>
                char.IsUpper(c) && i > 0 ? "_" + char.ToLowerInvariant(c) : char.ToLowerInvariant(c).ToString())));
    }
    public override int SaveChanges(bool acceptAllChangesOnSuccess) =>
        throw new InvalidOperationException("Use runtime heartbeat/inspection operations.");
    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default) =>
        throw new InvalidOperationException("Use runtime heartbeat/inspection operations.");
}
