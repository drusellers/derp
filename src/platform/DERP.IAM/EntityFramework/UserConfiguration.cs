using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DERP.IAM;

internal sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.ToTable("users");

        builder.HasKey(user => user.Id);

        builder.Property(user => user.Id)
            .HasColumnName("id")
            .ValueGeneratedNever();

        builder.Property(user => user.UserName)
            .HasColumnName("user_name")
            .HasMaxLength(IamDataDefaults.UserNameMaxLength)
            .IsRequired();

        builder.Property(user => user.NormalizedUserName)
            .HasColumnName("normalized_user_name")
            .HasMaxLength(IamDataDefaults.UserNameMaxLength)
            .IsRequired();

        builder.Property(user => user.DisplayName)
            .HasColumnName("display_name")
            .HasMaxLength(IamDataDefaults.DisplayNameMaxLength)
            .IsRequired();

        builder.Property(user => user.Email)
            .HasColumnName("email")
            .HasMaxLength(IamDataDefaults.EmailMaxLength);

        builder.Property(user => user.NormalizedEmail)
            .HasColumnName("normalized_email")
            .HasMaxLength(IamDataDefaults.EmailMaxLength);

        builder.Property(user => user.IsActive)
            .HasColumnName("is_active");

        builder.ConfigureDerpEntityColumns();

        builder.HasIndex(user => user.NormalizedUserName)
            .IsUnique()
            .HasDatabaseName("ux_users_normalized_user_name")
            .HasFilter("is_deleted = false");

        builder.HasIndex(user => user.NormalizedEmail)
            .HasDatabaseName("ix_users_normalized_email")
            .HasFilter("normalized_email is not null and is_deleted = false");
    }
}
