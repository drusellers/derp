using DERP.Abstractions.Onboarding;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DERP.Onboarding;

public sealed class RootConfiguration : IEntityTypeConfiguration<CompanyOnboarding>
{
    public void Configure(EntityTypeBuilder<CompanyOnboarding> b)
    {
        b.ToTable("onboarding", t =>
        {
            t.HasCheckConstraint("root_status", "status BETWEEN 0 AND 3");
            t.HasCheckConstraint("root_company", "company_id <> '00000000-0000-0000-0000-000000000000'");
            t.HasCheckConstraint("root_completed", "(status = 2) = (completed_at IS NOT NULL)");
        });
        b.HasKey(x => x.Id); b.Property(x => x.Id).ValueGeneratedNever();
        b.HasAlternateKey(x => new { x.CompanyId, x.Id });
        b.Property(x => x.DefinitionSnapshot).HasColumnType("jsonb"); b.Property(x => x.DefinitionHash).HasMaxLength(64);
        b.HasIndex(x => new { x.CompanyId, x.Status });
        b.HasIndex(x => x.CompanyId).IsUnique().HasFilter("status IN (0, 1)");
    }
}
public sealed class ItemConfiguration : IEntityTypeConfiguration<OnboardingItem>
{
    public void Configure(EntityTypeBuilder<OnboardingItem> b)
    {
        b.ToTable("onboarding_item", t =>
        {
            t.HasCheckConstraint("item_status", "status BETWEEN 0 AND 4");
            t.HasCheckConstraint("item_kind", "kind BETWEEN 0 AND 2");
            t.HasCheckConstraint("item_version", "definition_version > 0");
            t.HasCheckConstraint("item_required", "NOT (required AND status = 4)");
            t.HasCheckConstraint("item_completed", "(status = 3) = (completed_at IS NOT NULL)");
            t.HasCheckConstraint("item_title", "length(btrim(title)) > 0");
            t.HasCheckConstraint("item_stage", "stage IS NULL OR stage BETWEEN 0 AND 4");
        });
        b.HasKey(x => x.Id); b.Property(x => x.Id).ValueGeneratedNever();
        b.HasAlternateKey(x => new { x.CompanyId, x.OnboardingId, x.Id });
        b.HasOne<CompanyOnboarding>().WithMany().HasForeignKey(x => new { x.CompanyId, x.OnboardingId }).HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<OnboardingEntry>().WithMany().HasForeignKey(x => new { x.CompanyId, x.OnboardingId, x.SourceEntryId })
            .HasPrincipalKey(x => new { x.CompanyId, x.OnboardingId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.OnboardingId, x.DefinitionId }).IsUnique();
        b.HasIndex(x => new { x.OnboardingId, x.SourceEntryId }).IsUnique().HasFilter("source_entry_id IS NOT NULL");
        b.HasIndex(x => new { x.OnboardingId, x.ModuleId, x.Status });
        b.Property(x => x.DefinitionId).HasMaxLength(120); b.Property(x => x.ModuleId).HasMaxLength(120);
        b.Property(x => x.SectionId).HasMaxLength(120); b.Property(x => x.Title).HasMaxLength(200);
        b.Property(x => x.Description).HasMaxLength(8000); b.Property(x => x.AssignedTo).HasMaxLength(200);
        b.Property(x => x.DefinitionHash).HasMaxLength(64);
        b.Property(x => x.DefinitionSnapshot).HasColumnType("jsonb"); b.Property(x => x.ConfigurationReference).HasColumnType("jsonb");
    }
}
public sealed class EntryConfiguration : IEntityTypeConfiguration<OnboardingEntry>
{
    public void Configure(EntityTypeBuilder<OnboardingEntry> b)
    {
        b.ToTable("onboarding_entry", t =>
        {
            t.HasCheckConstraint("entry_type", "entry_type BETWEEN 0 AND 3");
            t.HasCheckConstraint("entry_stage", "stage BETWEEN 0 AND 4");
            t.HasCheckConstraint("entry_author", "length(btrim(author_id)) > 0");
            t.HasCheckConstraint("entry_content", "octet_length(content::text) <= 65536 AND content <> 'null'::jsonb");
            t.HasCheckConstraint("entry_not_self", "supersedes_entry_id IS NULL OR supersedes_entry_id <> id");
        });
        b.HasKey(x => x.Id); b.Property(x => x.Id).ValueGeneratedNever();
        b.HasAlternateKey(x => new { x.CompanyId, x.OnboardingId, x.Id });
        b.HasOne<CompanyOnboarding>().WithMany().HasForeignKey(x => new { x.CompanyId, x.OnboardingId }).HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<OnboardingItem>().WithMany().HasForeignKey(x => new { x.CompanyId, x.OnboardingId, x.ItemId }).HasPrincipalKey(x => new { x.CompanyId, x.OnboardingId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<OnboardingEntry>().WithMany().HasForeignKey(x => new { x.CompanyId, x.OnboardingId, x.SupersedesEntryId }).HasPrincipalKey(x => new { x.CompanyId, x.OnboardingId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.Content).HasColumnType("jsonb"); b.Property(x => x.ModuleId).HasMaxLength(120);
        b.Property(x => x.SourceModuleId).HasMaxLength(120); b.Property(x => x.AuthorId).HasMaxLength(200);
        b.Property(x => x.Sequence).HasDefaultValueSql("nextval('onboarding.entry_sequence')");
        b.HasIndex(x => x.Sequence).IsUnique(); b.HasIndex(x => new { x.OnboardingId, x.ItemId, x.Sequence });
        b.HasIndex(x => new { x.OnboardingId, x.ModuleId });
    }
}
public sealed class DependencyConfiguration : IEntityTypeConfiguration<OnboardingItemDependency>
{
    public void Configure(EntityTypeBuilder<OnboardingItemDependency> b)
    {
        b.ToTable("onboarding_item_dependency", t => t.HasCheckConstraint("dependency_not_self", "item_id <> depends_on_item_id"));
        b.HasKey(x => new { x.CompanyId, x.OnboardingId, x.ItemId, x.DependsOnItemId });
        b.HasOne<OnboardingItem>().WithMany().HasForeignKey(x => new { x.CompanyId, x.OnboardingId, x.ItemId }).HasPrincipalKey(x => new { x.CompanyId, x.OnboardingId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<OnboardingItem>().WithMany().HasForeignKey(x => new { x.CompanyId, x.OnboardingId, x.DependsOnItemId }).HasPrincipalKey(x => new { x.CompanyId, x.OnboardingId, x.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
public sealed class AttachmentConfiguration : IEntityTypeConfiguration<OnboardingAttachment>
{
    public void Configure(EntityTypeBuilder<OnboardingAttachment> b)
    {
        b.ToTable("onboarding_attachment", t => t.HasCheckConstraint("attachment_size", "size IS NULL OR size >= 0"));
        b.HasKey(x => x.Id); b.Property(x => x.Id).ValueGeneratedNever();
        b.HasOne<OnboardingEntry>().WithMany().HasForeignKey(x => new { x.CompanyId, x.OnboardingId, x.EntryId }).HasPrincipalKey(x => new { x.CompanyId, x.OnboardingId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.ObjectKey).HasMaxLength(1024); b.Property(x => x.Filename).HasMaxLength(255);
        b.Property(x => x.ContentType).HasMaxLength(200); b.Property(x => x.Checksum).HasMaxLength(200);
        b.HasIndex(x => new { x.EntryId, x.ObjectKey }).IsUnique();
    }
}
public sealed class OperationConfiguration : IEntityTypeConfiguration<OnboardingOperation>
{
    public void Configure(EntityTypeBuilder<OnboardingOperation> b)
    {
        b.ToTable("onboarding_operation"); b.HasKey(x => x.Id); b.Property(x => x.Id).ValueGeneratedNever();
        b.HasOne<CompanyOnboarding>().WithMany().HasForeignKey(x => new { x.CompanyId, x.OnboardingId }).HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.Operation).HasMaxLength(80); b.Property(x => x.RequestHash).HasMaxLength(64);
        b.Property(x => x.ActorId).HasMaxLength(200); b.Property(x => x.Result).HasColumnType("jsonb"); b.Property(x => x.Evidence).HasColumnType("jsonb");
    }
}
public sealed class BindingConfiguration : IEntityTypeConfiguration<LocalCompanyBinding>
{
    public void Configure(EntityTypeBuilder<LocalCompanyBinding> b)
    {
        b.ToTable("local_company_binding", t =>
        {
            t.HasCheckConstraint("binding_singleton", "id = 1");
            t.HasCheckConstraint("binding_company", "company_id <> '00000000-0000-0000-0000-000000000000'");
        });
        b.HasKey(x => x.Id); b.Property(x => x.Id).ValueGeneratedNever();
    }
}
