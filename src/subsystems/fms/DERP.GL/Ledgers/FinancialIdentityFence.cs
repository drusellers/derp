using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DERP.GL;

/// <summary>Technical snapshot fence for the host's optional database-company association; not financial truth.</summary>
internal sealed class FinancialIdentityFence
{
    public bool Singleton { get; private set; } = true;
    public long Revision { get; private set; }
}

internal sealed class FinancialIdentityFenceConfiguration : IEntityTypeConfiguration<FinancialIdentityFence>
{
    public void Configure(EntityTypeBuilder<FinancialIdentityFence> b)
    {
        b.ToTable("financial_identity_fence", t =>
        {
            t.HasCheckConstraint("ck_financial_identity_singleton", "singleton");
            t.HasCheckConstraint("ck_financial_identity_revision", "revision >= 0");
        });
        b.HasKey(e => e.Singleton);
        b.Property(e => e.Singleton).HasColumnName("singleton").HasDefaultValue(true);
        b.Property(e => e.Revision).HasColumnName("revision").HasDefaultValue(0L);
    }
}
