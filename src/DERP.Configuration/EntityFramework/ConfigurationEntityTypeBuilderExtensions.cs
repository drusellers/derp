using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DERP.Configuration;

internal static class ConfigurationEntityTypeBuilderExtensions
{
    public static void ConfigureDerpEntityColumns<TEntity>(this EntityTypeBuilder<TEntity> builder)
        where TEntity : DERP.Data.SoftDeletableEntity<Guid>
    {
        builder.Property(entity => entity.CreatedAt)
            .HasColumnName("created_at");

        builder.Property(entity => entity.CreatedBy)
            .HasColumnName("created_by");

        builder.Property(entity => entity.ModifiedAt)
            .HasColumnName("modified_at");

        builder.Property(entity => entity.ModifiedBy)
            .HasColumnName("modified_by");

        builder.Property(entity => entity.Version)
            .HasColumnName("version");

        builder.Property(entity => entity.IsDeleted)
            .HasColumnName("is_deleted");

        builder.Property(entity => entity.DeletedAt)
            .HasColumnName("deleted_at");

        builder.Property(entity => entity.DeletedBy)
            .HasColumnName("deleted_by");
    }
}
