using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
namespace DERP.GL;
/// <summary>Rebuildable movement cache, never the source of financial truth.</summary>
public sealed class LedgerAccountBalance
{
    public Guid LedgerId { get; private set; }
    public Guid FiscalPeriodId { get; private set; }
    public Guid AccountId { get; private set; }
    public Guid DimensionSetId { get; private set; }
    public decimal Debit { get; private set; }
    public decimal Credit { get; private set; }
}
internal sealed class LedgerAccountBalanceConfiguration : IEntityTypeConfiguration<LedgerAccountBalance>
{
    public void Configure(EntityTypeBuilder<LedgerAccountBalance> b)
    {
        b.ToTable("ledger_account_balances"); b.HasKey(x => new { x.LedgerId, x.FiscalPeriodId, x.AccountId, x.DimensionSetId });
        b.Property(x => x.LedgerId).HasColumnName("ledger_id"); b.Property(x => x.FiscalPeriodId).HasColumnName("fiscal_period_id");
        b.Property(x => x.AccountId).HasColumnName("account_id"); b.Property(x => x.DimensionSetId).HasColumnName("dimension_set_id");
        b.Property(x => x.Debit).HasColumnName("debit").HasPrecision(28,2); b.Property(x => x.Credit).HasColumnName("credit").HasPrecision(28,2);
        b.HasOne<Ledger>().WithMany().HasForeignKey(x => x.LedgerId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Account>().WithMany().HasForeignKey(x => x.AccountId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<FiscalPeriod>().WithMany().HasForeignKey(x => x.FiscalPeriodId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<DimensionSet>().WithMany().HasForeignKey(x => x.DimensionSetId).OnDelete(DeleteBehavior.Restrict);
    }
}
