using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DERP.Configuration;

internal sealed class ConfigurationEntryConfiguration : IEntityTypeConfiguration<ConfigurationEntry>
{
    public void Configure(EntityTypeBuilder<ConfigurationEntry> builder)
    {
        builder.ToTable("configuration_entries");

        builder.HasKey(entry => entry.Id);

        builder.Property(entry => entry.Id)
            .HasColumnName("id")
            .ValueGeneratedNever();

        builder.Property(entry => entry.Key)
            .HasColumnName("key")
            .HasMaxLength(ConfigurationDataDefaults.KeyMaxLength)
            .IsRequired();

        builder.Property(entry => entry.NormalizedKey)
            .HasColumnName("normalized_key")
            .HasMaxLength(ConfigurationDataDefaults.KeyMaxLength)
            .IsRequired();

        builder.Property(entry => entry.EnvironmentName)
            .HasColumnName("environment_name")
            .HasMaxLength(ConfigurationDataDefaults.EnvironmentNameMaxLength)
            .IsRequired();

        builder.Property(entry => entry.Value)
            .HasColumnName("value")
            .IsRequired();

        builder.Property(entry => entry.ContentType)
            .HasColumnName("content_type")
            .HasMaxLength(ConfigurationDataDefaults.ContentTypeMaxLength)
            .IsRequired();

        builder.Property(entry => entry.IsActive)
            .HasColumnName("is_active");

        builder.Property(entry => entry.Description)
            .HasColumnName("description")
            .HasMaxLength(ConfigurationDataDefaults.DescriptionMaxLength);

        builder.ConfigureDerpEntityColumns();

        builder.HasIndex(entry => new { entry.NormalizedKey, entry.EnvironmentName })
            .IsUnique()
            .HasDatabaseName("ux_configuration_entries_key_environment")
            .HasFilter("is_deleted = false");

        builder.HasIndex(entry => entry.EnvironmentName)
            .HasDatabaseName("ix_configuration_entries_environment_name");
    }
}
