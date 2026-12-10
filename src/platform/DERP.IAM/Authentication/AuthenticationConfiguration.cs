using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DERP.IAM;

internal sealed class BootstrapConfiguration : IEntityTypeConfiguration<AuthenticationBootstrap>
{
    public void Configure(EntityTypeBuilder<AuthenticationBootstrap> b)
    {
        b.ToTable("authentication_bootstrap", t => t.HasCheckConstraint("ck_bootstrap_singleton", "id = 1"));
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        b.Property(x => x.UserId).HasColumnName("user_id");
        b.Property(x => x.InitializedAt).HasColumnName("initialized_at");
        b.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
    }
}
internal sealed class SessionConfiguration : IEntityTypeConfiguration<AuthenticationSession>
{
    public void Configure(EntityTypeBuilder<AuthenticationSession> b)
    {
        b.ToTable("authentication_sessions", t =>
        {
            t.HasCheckConstraint("ck_session_hash", "reference_hash ~ '^[0-9A-F]{64}$'");
            t.HasCheckConstraint("ck_session_dates", "last_activity_at >= created_at AND expires_at = created_at + interval '8 hours'");
        });
        b.HasKey(x => x.ReferenceHash);
        b.Property(x => x.ReferenceHash).HasColumnName("reference_hash").HasMaxLength(64);
        b.Property(x => x.UserId).HasColumnName("user_id");
        b.Property(x => x.IdentityId).HasColumnName("identity_id");
        b.Property(x => x.CreatedAt).HasColumnName("created_at");
        b.Property(x => x.LastActivityAt).HasColumnName("last_activity_at");
        b.Property(x => x.ExpiresAt).HasColumnName("expires_at");
        b.Property(x => x.RevokedAt).HasColumnName("revoked_at");
        b.HasOne<Identity>().WithMany().HasForeignKey(x => new { x.IdentityId, x.UserId })
            .HasPrincipalKey(x => new { x.Id, x.UserId }).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => x.UserId);
        b.HasIndex(x => x.ExpiresAt);
    }
}
