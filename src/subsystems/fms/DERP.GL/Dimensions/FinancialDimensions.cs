using DERP.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DERP.GL;

public sealed class FinancialDimension : Entity<Guid>
{
    private FinancialDimension() { }
    internal FinancialDimension(Guid id, Guid legalEntityId, string code, string name)
    { Id = id; LegalEntityId = legalEntityId; Code = code; Name = name; }
    public Guid LegalEntityId { get; private set; }
    public string Code { get; private set; } = "";
    public string Name { get; private set; } = "";
    public bool IsActive { get; internal set; } = true;
}
public sealed class FinancialDimensionValue : Entity<Guid>
{
    private FinancialDimensionValue() { }
    internal FinancialDimensionValue(Guid id, Guid dimensionId, string code, string name)
    { Id = id; DimensionId = dimensionId; Code = code; Name = name; }
    public Guid DimensionId { get; private set; }
    public string Code { get; private set; } = "";
    public string Name { get; private set; } = "";
    public bool IsActive { get; internal set; } = true;
}
public sealed class DimensionSet : Entity<Guid>
{
    private DimensionSet() { }
    internal DimensionSet(Guid ledgerId, string key) { Id = Guid.NewGuid(); LedgerId = ledgerId; CanonicalKey = key; }
    public Guid LedgerId { get; private set; }
    public string CanonicalKey { get; private set; } = "_";
}
public sealed class DimensionSetMember : Entity<Guid>
{
    private DimensionSetMember() { }
    internal DimensionSetMember(Guid setId, Guid dimensionId, Guid valueId)
    { Id = Guid.NewGuid(); DimensionSetId = setId; DimensionId = dimensionId; ValueId = valueId; }
    public Guid DimensionSetId { get; private set; }
    public Guid DimensionId { get; private set; }
    public Guid ValueId { get; private set; }
}
internal sealed class DimensionConfiguration : IEntityTypeConfiguration<FinancialDimension>, IEntityTypeConfiguration<FinancialDimensionValue>,
    IEntityTypeConfiguration<DimensionSet>, IEntityTypeConfiguration<DimensionSetMember>
{
    public void Configure(EntityTypeBuilder<FinancialDimension> b)
    {
        GlColumns.Configure(b); b.ToTable("financial_dimensions");
        b.Property(x => x.LegalEntityId).HasColumnName("legal_entity_id");
        b.Property(x => x.Code).HasColumnName("code").HasMaxLength(50); b.Property(x => x.Name).HasColumnName("name").HasMaxLength(200);
        b.Property(x => x.IsActive).HasColumnName("is_active"); b.HasIndex(x => new { x.LegalEntityId, x.Code }).IsUnique();
        b.HasOne<LegalEntity>().WithMany().HasForeignKey(x => x.LegalEntityId).OnDelete(DeleteBehavior.Restrict);
    }
    public void Configure(EntityTypeBuilder<FinancialDimensionValue> b)
    {
        GlColumns.Configure(b); b.ToTable("financial_dimension_values");
        b.Property(x => x.DimensionId).HasColumnName("dimension_id");
        b.Property(x => x.Code).HasColumnName("code").HasMaxLength(50); b.Property(x => x.Name).HasColumnName("name").HasMaxLength(200);
        b.Property(x => x.IsActive).HasColumnName("is_active"); b.HasIndex(x => new { x.DimensionId, x.Code }).IsUnique();
        b.HasAlternateKey(x => new { x.Id, x.DimensionId });
        b.HasOne<FinancialDimension>().WithMany().HasForeignKey(x => x.DimensionId).OnDelete(DeleteBehavior.Restrict);
    }
    public void Configure(EntityTypeBuilder<DimensionSet> b)
    {
        GlColumns.Configure(b); b.ToTable("dimension_sets"); b.Property(x => x.LedgerId).HasColumnName("ledger_id");
        b.Property(x => x.CanonicalKey).HasColumnName("canonical_key").HasMaxLength(2400);
        b.Property<ulong>("CreationTransaction").HasColumnName("creation_transaction").HasColumnType("xid8").HasDefaultValueSql("pg_current_xact_id()");
        b.HasIndex(x => new { x.LedgerId, x.CanonicalKey }).IsUnique();
        b.HasOne<Ledger>().WithMany().HasForeignKey(x => x.LedgerId).OnDelete(DeleteBehavior.Restrict);
    }
    public void Configure(EntityTypeBuilder<DimensionSetMember> b)
    {
        GlColumns.Configure(b); b.ToTable("dimension_set_members");
        b.Property(x => x.DimensionSetId).HasColumnName("dimension_set_id"); b.Property(x => x.DimensionId).HasColumnName("dimension_id"); b.Property(x => x.ValueId).HasColumnName("value_id");
        b.HasIndex(x => new { x.DimensionSetId, x.DimensionId }).IsUnique();
        b.HasOne<DimensionSet>().WithMany().HasForeignKey(x => x.DimensionSetId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<FinancialDimensionValue>().WithMany().HasForeignKey(x => new { x.ValueId, x.DimensionId }).HasPrincipalKey(x => new { x.Id, x.DimensionId }).OnDelete(DeleteBehavior.Restrict);
    }
}
