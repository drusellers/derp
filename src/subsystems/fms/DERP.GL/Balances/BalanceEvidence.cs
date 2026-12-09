using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
namespace DERP.GL;
/// <summary>Technical exactly-once cache application marker, not a business journal or event store.</summary>
public sealed class JournalBalanceEffect { public Guid JournalId { get; private set; } }
/// <summary>Retained rebuild input; rebuilding never edits financial facts.</summary>
public sealed class BalanceRebuildReceipt
{
    public Guid CommandId { get; private set; }
    public Guid LedgerId { get; private set; }
    public string Actor { get; private set; }="";
    public string Reason { get; private set; }="";
    public DateTimeOffset OccurredAt { get; private set; }
}
internal sealed class BalanceEvidenceConfiguration : IEntityTypeConfiguration<JournalBalanceEffect>,IEntityTypeConfiguration<BalanceRebuildReceipt>
{
    public void Configure(EntityTypeBuilder<JournalBalanceEffect> b)
    {
        b.ToTable("journal_balance_effects"); b.HasKey(x=>x.JournalId).HasName("journal_balance_effects_pkey");
        b.Property(x=>x.JournalId).HasColumnName("journal_id");
        b.HasOne<JournalEntry>().WithMany().HasForeignKey(x=>x.JournalId).OnDelete(DeleteBehavior.Restrict).HasConstraintName("journal_balance_effects_journal_id_fkey");
    }
    public void Configure(EntityTypeBuilder<BalanceRebuildReceipt> b)
    {
        b.ToTable("balance_rebuild_receipts"); b.HasKey(x=>x.CommandId).HasName("balance_rebuild_receipts_pkey");
        b.Property(x=>x.CommandId).HasColumnName("command_id"); b.Property(x=>x.LedgerId).HasColumnName("ledger_id");
        b.Property(x=>x.Actor).HasColumnName("actor").HasColumnType("text"); b.Property(x=>x.Reason).HasColumnName("reason").HasColumnType("text");
        b.Property(x=>x.OccurredAt).HasColumnName("occurred_at");
        b.HasOne<Ledger>().WithMany().HasForeignKey(x=>x.LedgerId).OnDelete(DeleteBehavior.Restrict).HasConstraintName("balance_rebuild_receipts_ledger_id_fkey");
        b.HasIndex(x=>x.LedgerId).HasDatabaseName("ix_balance_rebuild_receipts_ledger_id");
    }
}
