using DERP.Data;
using Microsoft.EntityFrameworkCore;

namespace DERP.Onboarding;

public sealed class OnboardingDbContext(DbContextOptions<OnboardingDbContext> options) : DerpDbContext(options)
{
    public const string Schema = "onboarding";
    protected override string? DefaultSchema => Schema;
    public DbSet<CompanyOnboarding> Onboardings => Set<CompanyOnboarding>();
    public DbSet<OnboardingItem> Items => Set<OnboardingItem>();
    public DbSet<OnboardingEntry> Entries => Set<OnboardingEntry>();
    public DbSet<OnboardingAttachment> Attachments => Set<OnboardingAttachment>();
    public DbSet<OnboardingItemDependency> Dependencies => Set<OnboardingItemDependency>();
    public DbSet<OnboardingOperation> Operations => Set<OnboardingOperation>();
    public DbSet<LocalCompanyBinding> CompanyBindings => Set<LocalCompanyBinding>();
    internal bool Workflow { get; set; }

    protected override void ConfigureModel(ModelBuilder model)
    {
        model.HasSequence<long>("entry_sequence", Schema);
        foreach (var type in model.Model.GetEntityTypes())
            foreach (var property in type.GetProperties())
                property.SetColumnName(string.Concat(property.Name.Select((c, i) =>
                    char.IsUpper(c) && i > 0 ? "_" + char.ToLowerInvariant(c) : char.ToLowerInvariant(c).ToString())));
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess) => SaveChangesAsync(acceptAllChangesOnSuccess).GetAwaiter().GetResult();
    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken ct = default)
    {
        ChangeTracker.DetectChanges();
        foreach (var entry in ChangeTracker.Entries().Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted))
        {
            if (!Workflow || entry.State == EntityState.Deleted
                || entry.State == EntityState.Modified && entry.Entity is not (CompanyOnboarding or OnboardingItem))
                throw new InvalidOperationException("Use onboarding operations. History and identities are retained.");
            if (entry.State != EntityState.Modified) continue;
            var allowed = entry.Entity is CompanyOnboarding
                ? new[] { "Status", "StartedAt", "CompletedAt", "Version", "ModifiedAt", "ModifiedBy" }
                : new[] { "Status", "AssignedTo", "ConfigurationReference", "CompletedAt", "Stage", "Version", "ModifiedAt", "ModifiedBy" };
            if (entry.Properties.Any(p => p.IsModified && !allowed.Contains(p.Metadata.Name)))
                throw new InvalidOperationException("Onboarding scope and definition snapshots are immutable.");
        }
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, ct);
    }
}
