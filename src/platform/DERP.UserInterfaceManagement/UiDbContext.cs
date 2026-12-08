using DERP.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace DERP.UI;

public sealed class UiDbContext(DbContextOptions<UiDbContext> options) : DerpDbContext(options)
{
    public const string Schema = "ui";
    protected override string? DefaultSchema => Schema;
    public DbSet<ScreenLayout> Layouts => Set<ScreenLayout>();
    public DbSet<WidgetPlacement> Placements => Set<WidgetPlacement>();
    public DbSet<RoleLayoutOverride> RoleOverrides => Set<RoleLayoutOverride>();
    public DbSet<WorkspaceNavigation> WorkspaceNavigation => Set<WorkspaceNavigation>();
    protected override void ConfigureModel(ModelBuilder model)
    {
        var navigation = model.Entity<WorkspaceNavigation>();
        navigation.ToTable("workspace_navigation", Schema, t =>
        {
            t.HasCheckConstraint("ck_workspace_navigation_singleton", "id = 'aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa'::uuid");
            t.HasCheckConstraint("ck_workspace_navigation_payload", "format_version = 1 AND jsonb_typeof(payload) = 'object' AND octet_length(payload::text) <= 262144");
        });
        navigation.HasKey(n => n.Id); navigation.Property(n => n.Id).ValueGeneratedNever();
        navigation.Property(n => n.Payload).HasColumnType("jsonb").IsRequired();
        var navigationVersion = navigation.Property(n => n.Version).HasDefaultValueSql("gen_random_uuid()").ValueGeneratedOnAddOrUpdate();
        navigationVersion.Metadata.SetBeforeSaveBehavior(PropertySaveBehavior.Ignore);
        navigationVersion.Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Ignore);
        var layout = model.Entity<ScreenLayout>();
        layout.ToTable("screen_layouts", Schema, t =>
        {
            t.HasCheckConstraint("ck_screen_layout", "scope = 'global' AND btrim(name) <> '' AND screen_key ~ '^[A-Za-z0-9][A-Za-z0-9._-]{0,119}$'");
        });
        layout.HasKey(l => l.Id); layout.Property(l => l.Id).ValueGeneratedNever();
        layout.HasAlternateKey(l => new { l.Id, l.ScreenKey });
        layout.Property(l => l.ScreenKey).HasMaxLength(120).IsRequired();
        layout.Property(l => l.Name).HasMaxLength(200).IsRequired();
        layout.Property(l => l.Scope).HasMaxLength(20).IsRequired();
        layout.HasIndex(l => new { l.ScreenKey, l.Name }).IsUnique();
        layout.HasIndex(l => l.ScreenKey).IsUnique().HasFilter("is_default");
        var version = layout.Property(l => l.Version).HasDefaultValueSql("gen_random_uuid()").ValueGeneratedOnAddOrUpdate();
        version.Metadata.SetBeforeSaveBehavior(PropertySaveBehavior.Ignore);
        version.Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Ignore);
        layout.HasMany(l => l.Placements).WithOne().HasForeignKey(p => p.LayoutId).OnDelete(DeleteBehavior.Cascade);
        var role = model.Entity<RoleLayoutOverride>();
        role.ToTable("role_layout_overrides", Schema, t =>
            t.HasCheckConstraint("ck_role_layout_override", "role_key ~ '^[a-z][a-z0-9-]{0,39}$' AND screen_key ~ '^[A-Za-z0-9][A-Za-z0-9._-]{0,119}$'"));
        role.HasKey(o => o.Id); role.Property(o => o.Id).ValueGeneratedNever();
        role.Property(o => o.ScreenKey).HasMaxLength(120).IsRequired();
        role.Property(o => o.RoleKey).HasMaxLength(40).IsRequired();
        role.HasIndex(o => new { o.ScreenKey, o.RoleKey }).IsUnique();
        role.HasOne<ScreenLayout>().WithMany().HasForeignKey(o => new { o.LayoutId, o.ScreenKey })
            .HasPrincipalKey(l => new { l.Id, l.ScreenKey }).OnDelete(DeleteBehavior.Restrict);
        var roleVersion = role.Property(o => o.Version).HasDefaultValueSql("gen_random_uuid()").ValueGeneratedOnAddOrUpdate();
        roleVersion.Metadata.SetBeforeSaveBehavior(PropertySaveBehavior.Ignore);
        roleVersion.Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Ignore);
        var placement = model.Entity<WidgetPlacement>();
        placement.ToTable("widget_placements", Schema, t =>
        {
            t.HasCheckConstraint("ck_widget_configuration", "configuration_version > 0 AND jsonb_typeof(configuration) = 'object' AND octet_length(configuration::text) <= 16384");
            t.HasCheckConstraint("ck_widget_geometry", "column_span BETWEEN 1 AND 12 AND (column_start IS NULL OR (column_start >= 1 AND column_start::bigint + column_span <= 13)) AND row_span BETWEEN 1 AND 1000 AND (row_start IS NULL OR (row_start >= 1 AND row_start::bigint + row_span <= 1001))");
        });
        placement.HasKey(p => p.Id); placement.Property(p => p.Id).ValueGeneratedNever();
        placement.Property(p => p.WidgetKey).HasMaxLength(120).IsRequired();
        placement.Property(p => p.RegionKey).HasMaxLength(120).IsRequired();
        placement.Property(p => p.Configuration).HasColumnType("jsonb").IsRequired();
        placement.HasIndex(p => new { p.LayoutId, p.RegionKey, p.SortOrder });
        foreach (var entity in model.Model.GetEntityTypes())
            foreach (var property in entity.GetProperties())
                property.SetColumnName(string.Concat(property.Name.Select((c, i) => char.IsUpper(c) && i > 0 ? "_" + char.ToLowerInvariant(c) : char.ToLowerInvariant(c).ToString())));
    }
}
