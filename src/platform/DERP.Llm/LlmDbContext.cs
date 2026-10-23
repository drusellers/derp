using DERP.Data;
using Microsoft.EntityFrameworkCore;

namespace DERP.Llm;

public sealed class CatalogProvider : Entity<Guid>
{
    public string ProviderId { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Api { get; set; }
    public string Metadata { get; set; } = "{}";
    public bool Available { get; set; }
}

public sealed class CatalogModel : Entity<Guid>
{
    public string ProviderId { get; set; } = "";
    public string ModelId { get; set; } = "";
    public string Name { get; set; } = "";
    public string Metadata { get; set; } = "{}";
    public decimal? InputPrice { get; set; }
    public decimal? OutputPrice { get; set; }
    public decimal? CacheReadPrice { get; set; }
    public decimal? CacheWritePrice { get; set; }
    public bool TextOutput { get; set; }
    public bool Available { get; set; }
}

public sealed class CatalogState : Entity<Guid>
{
    public string SourceUrl { get; set; } = "https://models.dev/api.json";
    public string? ContentHash { get; set; }
    public DateTimeOffset? LastSuccess { get; set; }
    public DateTimeOffset? LastAttempt { get; set; }
    public string? LastFailure { get; set; }
}

public sealed class ApprovedModel : Entity<Guid>
{
    public string EnvironmentName { get; set; } = "";
    public string Provider { get; set; } = "";
    public string Endpoint { get; set; } = "";
    public string ModelId { get; set; } = "";
    public string? CatalogProviderId { get; set; }
    public string Overrides { get; set; } = "{}";
    public bool IsApproved { get; set; }
}

public sealed class LlmProfile : Entity<Guid>
{
    public string EnvironmentName { get; set; } = "";
    public string Name { get; set; } = "";
    public string NormalizedName { get; set; } = "";
    public bool IsActive { get; set; } = true;
}

public sealed class ProfileEntry : Entity<Guid>
{
    public string EnvironmentName { get; set; } = "";
    public Guid ProfileId { get; set; }
    public Guid ApprovedModelId { get; set; }
    public string Alias { get; set; } = "";
    public string Role { get; set; } = "systemtwo";
    public string? Effort { get; set; }
}

public sealed class EnvironmentDefault : Entity<Guid>
{
    public string EnvironmentName { get; set; } = "";
    public Guid? ProfileId { get; set; }
}

public sealed class LlmDbContext(DbContextOptions<LlmDbContext> options) : DerpDbContext(options)
{
    public const string Schema = "llm";
    protected override string? DefaultSchema => Schema;
    public DbSet<CatalogProvider> CatalogProviders => Set<CatalogProvider>();
    public DbSet<CatalogModel> CatalogModels => Set<CatalogModel>();
    public DbSet<CatalogState> CatalogStates => Set<CatalogState>();
    public DbSet<ApprovedModel> ApprovedModels => Set<ApprovedModel>();
    public DbSet<LlmProfile> Profiles => Set<LlmProfile>();
    public DbSet<ProfileEntry> ProfileEntries => Set<ProfileEntry>();
    public DbSet<EnvironmentDefault> EnvironmentDefaults => Set<EnvironmentDefault>();

    protected override void ConfigureModel(ModelBuilder b)
    {
        var p = b.Entity<CatalogProvider>();
        p.ToTable("catalog_providers");
        p.HasAlternateKey(x => x.ProviderId);
        p.Property(x => x.ProviderId).HasMaxLength(200);
        p.Property(x => x.Name).HasMaxLength(300);
        p.Property(x => x.Api).HasMaxLength(2048);
        p.Property(x => x.Metadata).HasColumnType("jsonb");
        var m = b.Entity<CatalogModel>();
        m.ToTable("catalog_models", t => t.HasCheckConstraint("catalog_prices_nonnegative", "\"InputPrice\" >= 0 AND \"OutputPrice\" >= 0 AND \"CacheReadPrice\" >= 0 AND \"CacheWritePrice\" >= 0"));
        m.HasAlternateKey(x => new { x.ProviderId, x.ModelId });
        m.Property(x => x.ProviderId).HasMaxLength(200);
        m.Property(x => x.ModelId).HasMaxLength(200);
        m.Property(x => x.Name).HasMaxLength(300);
        m.Property(x => x.Metadata).HasColumnType("jsonb");
        foreach (var field in new[] { "InputPrice", "OutputPrice", "CacheReadPrice", "CacheWritePrice" }) m.Property<decimal?>(field).HasPrecision(24, 10);
        m.HasOne<CatalogProvider>().WithMany().HasForeignKey(x => x.ProviderId).HasPrincipalKey(x => x.ProviderId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<CatalogState>().ToTable("catalog_state");
        b.Entity<CatalogState>().HasIndex(x => x.SourceUrl).IsUnique();
        b.Entity<CatalogState>().Property(x => x.SourceUrl).HasMaxLength(2048);
        var a = b.Entity<ApprovedModel>();
        a.ToTable("approved_models", t => t.HasCheckConstraint("approved_provider", "\"Provider\" IN ('openai','kimi','jev')"));
        a.HasAlternateKey(x => new { x.Id, x.EnvironmentName });
        a.HasIndex(x => new { x.EnvironmentName, x.Provider, x.Endpoint, x.ModelId }).IsUnique();
        a.Property(x => x.EnvironmentName).HasMaxLength(100);
        a.Property(x => x.Provider).HasMaxLength(20);
        a.Property(x => x.Endpoint).HasMaxLength(2048);
        a.Property(x => x.ModelId).HasMaxLength(200);
        a.Property(x => x.CatalogProviderId).HasMaxLength(200);
        a.Property(x => x.Overrides).HasColumnType("jsonb");
        a.HasOne<CatalogModel>().WithMany().HasForeignKey(x => new { x.CatalogProviderId, x.ModelId }).HasPrincipalKey(x => new { x.ProviderId, x.ModelId }).OnDelete(DeleteBehavior.Restrict);
        var f = b.Entity<LlmProfile>();
        f.ToTable("profiles");
        f.HasAlternateKey(x => new { x.Id, x.EnvironmentName });
        f.HasIndex(x => new { x.EnvironmentName, x.NormalizedName }).IsUnique();
        f.Property(x => x.EnvironmentName).HasMaxLength(100);
        f.Property(x => x.Name).HasMaxLength(100);
        f.Property(x => x.NormalizedName).HasMaxLength(100);
        var e = b.Entity<ProfileEntry>();
        e.ToTable("profile_entries", t => t.HasCheckConstraint("profile_role", "\"Role\" IN ('systemone','systemtwo')"));
        e.Property(x => x.EnvironmentName).HasMaxLength(100);
        e.Property(x => x.Alias).HasMaxLength(100);
        e.Property(x => x.Role).HasMaxLength(20);
        e.Property(x => x.Effort).HasMaxLength(100);
        e.HasIndex(x => new { x.ProfileId, x.Alias }).IsUnique();
        e.HasIndex(x => x.ProfileId).IsUnique().HasFilter("\"Role\" = 'systemone'");
        e.HasOne<LlmProfile>().WithMany().HasForeignKey(x => new { x.ProfileId, x.EnvironmentName }).HasPrincipalKey(x => new { x.Id, x.EnvironmentName }).OnDelete(DeleteBehavior.Restrict);
        e.HasOne<ApprovedModel>().WithMany().HasForeignKey(x => new { x.ApprovedModelId, x.EnvironmentName }).HasPrincipalKey(x => new { x.Id, x.EnvironmentName }).OnDelete(DeleteBehavior.Restrict);
        var d = b.Entity<EnvironmentDefault>();
        d.ToTable("environment_defaults");
        d.Property(x => x.EnvironmentName).HasMaxLength(100);
        d.HasIndex(x => x.EnvironmentName).IsUnique();
        d.HasOne<LlmProfile>().WithMany().HasForeignKey(x => new { x.ProfileId, x.EnvironmentName }).HasPrincipalKey(x => new { x.Id, x.EnvironmentName }).OnDelete(DeleteBehavior.Restrict);
    }

    private void ValidateRetention()
    {
        if (ChangeTracker.Entries().Any(e => e.State == EntityState.Deleted && e.Entity is not ProfileEntry))
            throw new InvalidOperationException("LLM records are retained; revoke or deactivate them instead.");
    }
    public override int SaveChanges(bool acceptAllChangesOnSuccess) { ValidateRetention(); return base.SaveChanges(acceptAllChangesOnSuccess); }
    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken ct = default)
    { ValidateRetention(); return base.SaveChangesAsync(acceptAllChangesOnSuccess, ct); }
}
