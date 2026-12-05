using DERP.Data;
using Microsoft.EntityFrameworkCore;

namespace DERP.FunctionalDesign;

public sealed class FunctionalDesignDbContext(DbContextOptions<FunctionalDesignDbContext> options) : DerpDbContext(options)
{
    public const string Schema = "functional_design";
    protected override string? DefaultSchema => Schema;
    public DbSet<DesignSession> Sessions => Set<DesignSession>();
    public DbSet<DesignOperation> Operations => Set<DesignOperation>();
    internal bool Workflow { get; set; }
    protected override void ConfigureModel(ModelBuilder model)
    {
        model.HasSequence<long>("operation_seq", Schema);
        var sessions = model.Entity<DesignSession>();
        sessions.ToTable("sessions"); sessions.Property(e => e.Name).HasMaxLength(200);
        sessions.Property(e => e.AnswersJson).HasColumnType("jsonb");
        sessions.Property(e => e.EnvironmentName).HasMaxLength(200);
        sessions.HasIndex(e => new { e.CreatedAt, e.Id });
        var operations = model.Entity<DesignOperation>();
        operations.ToTable("operations"); operations.Property(e => e.Actor).HasMaxLength(200);
        operations.Property(e => e.Operation).HasMaxLength(80);
        operations.Property(e => e.Sequence).HasDefaultValueSql("nextval('functional_design.operation_seq')");
        operations.HasIndex(e => e.Sequence).IsUnique();
        operations.HasOne<DesignSession>().WithMany().HasForeignKey(e => e.SessionId).OnDelete(DeleteBehavior.Restrict);
        operations.Property(e => e.ResultJson).HasColumnType("jsonb"); operations.Property(e => e.EvidenceJson).HasColumnType("jsonb");
        operations.Property(e => e.EvaluationJson).HasColumnType("jsonb");
        foreach (var type in model.Model.GetEntityTypes())
        {
            var b = model.Entity(type.ClrType); b.HasKey("Id"); b.Property<Guid>("Id").ValueGeneratedNever();
            foreach (var property in type.GetProperties()) property.SetColumnName(string.Concat(property.Name.Select((c,i) =>
                char.IsUpper(c) && i > 0 ? "_" + char.ToLowerInvariant(c) : char.ToLowerInvariant(c).ToString())));
        }
    }
    public override int SaveChanges(bool acceptAllChangesOnSuccess) => SaveChangesAsync(acceptAllChangesOnSuccess).GetAwaiter().GetResult();
    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        ChangeTracker.DetectChanges();
        var changes = ChangeTracker.Entries().Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted).ToArray();
        if (changes.Any(e => !Workflow || e.State == EntityState.Deleted || (e.Entity is DesignOperation && e.State == EntityState.Modified)))
            throw new InvalidOperationException("Use FDD operations; interviews and immutable history are retained.");
        foreach (var e in ChangeTracker.Entries<DesignSession>().Where(e => e.State == EntityState.Modified))
            if (e.Properties.Any(p => p.IsModified && p.Metadata.Name is not (nameof(DesignSession.AnswersJson) or nameof(DesignSession.Status)
                or nameof(DesignSession.LastAppliedFingerprint) or nameof(DesignSession.Version) or nameof(DesignSession.ModifiedAt) or nameof(DesignSession.ModifiedBy))))
                throw new InvalidOperationException("Interview identity, scope and definition snapshot are immutable. Create a new interview to upgrade.");
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }
}
