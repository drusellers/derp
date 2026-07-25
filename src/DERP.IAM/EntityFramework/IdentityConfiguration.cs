using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DERP.IAM;

internal sealed class IdentityConfiguration : IEntityTypeConfiguration<Identity>
{
    public void Configure(EntityTypeBuilder<Identity> builder)
    {
        builder.ToTable("identities");

        builder.HasKey(identity => identity.Id);

        builder.Property(identity => identity.Id)
            .HasColumnName("id")
            .ValueGeneratedNever();

        builder.Property(identity => identity.UserId)
            .HasColumnName("user_id");

        builder.Property(identity => identity.Provider)
            .HasColumnName("provider")
            .HasMaxLength(IamDataDefaults.IdentityProviderMaxLength)
            .IsRequired();

        builder.Property(identity => identity.Subject)
            .HasColumnName("subject")
            .HasMaxLength(IamDataDefaults.IdentitySubjectMaxLength)
            .IsRequired();

        builder.Property(identity => identity.Email)
            .HasColumnName("email")
            .HasMaxLength(IamDataDefaults.EmailMaxLength);

        builder.Property(identity => identity.NormalizedEmail)
            .HasColumnName("normalized_email")
            .HasMaxLength(IamDataDefaults.EmailMaxLength);

        builder.Property(identity => identity.IsActive)
            .HasColumnName("is_active");

        builder.Property(identity => identity.PasswordHash)
            .HasColumnName("password_hash")
            .HasMaxLength(IamDataDefaults.PasswordHashMaxLength);

        builder.Property(identity => identity.PasswordHashAlgorithm)
            .HasColumnName("password_hash_algorithm")
            .HasMaxLength(IamDataDefaults.PasswordHashAlgorithmMaxLength);

        builder.Property(identity => identity.LastAuthenticatedAt)
            .HasColumnName("last_authenticated_at");

        builder.ConfigureDerpEntityColumns();

        builder.HasOne(identity => identity.User)
            .WithMany(user => user.Identities)
            .HasForeignKey(identity => identity.UserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(identity => new { identity.Provider, identity.Subject })
            .IsUnique()
            .HasDatabaseName("ux_identities_provider_subject")
            .HasFilter("is_deleted = false");

        builder.HasIndex(identity => identity.UserId)
            .HasDatabaseName("ix_identities_user_id");
    }
}
