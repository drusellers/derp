using DERP.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DERP.GL;

internal sealed class AccountConfiguration : IEntityTypeConfiguration<Account>
{
    public void Configure(EntityTypeBuilder<Account> builder)
    {
        builder.ToTable("accounts", table =>
        {
            table.HasCheckConstraint("ck_accounts_type", "type IN ('Asset', 'Liability', 'Equity', 'Revenue', 'Expense')");
            table.HasCheckConstraint("ck_accounts_names", "btrim(number) <> '' AND btrim(name) <> ''");
        });
        GlColumns.Configure(builder);
        builder.Property(a => a.ChartOfAccountsId).HasColumnName("chart_of_accounts_id");
        builder.HasIndex(a => new { a.Id, a.ChartOfAccountsId }).IsUnique();
        builder.HasOne<ChartOfAccounts>().WithMany().HasForeignKey(a => a.ChartOfAccountsId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(a => a.Number).HasColumnName("number").HasMaxLength(50).IsRequired();
        builder.Property(a => a.Name).HasColumnName("name").HasMaxLength(200).IsRequired();
        builder.Property(a => a.Type).HasColumnName("type").HasConversion<string>().HasMaxLength(20);
        builder.Property(a => a.IsActive).HasColumnName("is_active");
        builder.HasIndex(a => new { a.ChartOfAccountsId, a.Number }).IsUnique();
    }
}

internal sealed class JournalEntryConfiguration : IEntityTypeConfiguration<JournalEntry>
{
    public void Configure(EntityTypeBuilder<JournalEntry> builder)
    {
        builder.ToTable("journal_entries", table =>
        {
            table.HasCheckConstraint("ck_journal_entries_status",
                "(status IN ('Draft', 'Validated', 'Cancelled') AND posted_at IS NULL AND posted_by IS NULL) OR (status = 'Posted' AND posted_at IS NOT NULL AND btrim(posted_by) <> '' AND posted_by IS NOT NULL)");
            table.HasCheckConstraint("ck_journal_posting_intent", "posting_intent IN ('Standard', 'Adjustment')");
            table.HasCheckConstraint("ck_journal_entries_source",
                "(source_module IS NULL AND source_document_id IS NULL) OR (source_module IS NOT NULL AND source_document_id IS NOT NULL AND btrim(source_module) <> '' AND btrim(source_document_id) <> '')");
            table.HasCheckConstraint("ck_journal_entries_description", "btrim(description) <> '' AND btrim(source_effect) <> ''");
            table.HasCheckConstraint("ck_journal_entries_validation", "(validated_at IS NULL AND validated_by IS NULL AND status IN ('Draft', 'Cancelled')) OR (validated_at IS NOT NULL AND validated_by IS NOT NULL AND btrim(validated_by) <> '' AND status IN ('Validated', 'Posted', 'Cancelled'))");
        });
        GlColumns.Configure(builder);
        builder.Property(j => j.LedgerId).HasColumnName("ledger_id");
        builder.Property(j => j.ChartOfAccountsId).HasColumnName("chart_of_accounts_id");
        builder.HasIndex(j => new { j.Id, j.ChartOfAccountsId }).IsUnique();
        builder.HasOne<Ledger>().WithMany().HasForeignKey(j => new { j.LedgerId, j.ChartOfAccountsId })
            .HasPrincipalKey(l => new { l.Id, l.ChartOfAccountsId }).OnDelete(DeleteBehavior.Restrict);
        // Top-level PostgreSQL XID, assigned by the deployment trigger (safe across EF savepoints).
        builder.Property<ulong?>("PostedTransaction").HasColumnName("posted_transaction").HasColumnType("xid8").ValueGeneratedOnAddOrUpdate();
        builder.Ignore(j => j.RecordedAt);
        builder.Property(j => j.OccurrenceDate).HasColumnName("occurrence_date");
        builder.Property(j => j.PostingIntent).HasColumnName("posting_intent").HasConversion<string>().HasMaxLength(20).HasDefaultValue(JournalPostingIntent.Standard);
        builder.Property(j => j.SourceEffect).HasColumnName("source_effect").HasMaxLength(100);
        builder.Property(j => j.ValidatedAt).HasColumnName("validated_at");
        builder.Property(j => j.ValidatedBy).HasColumnName("validated_by").HasMaxLength(200);
        builder.Property(j => j.ReversesJournalId).HasColumnName("reverses_journal_id");
        builder.HasIndex(j => j.ReversesJournalId).IsUnique();
        builder.HasIndex(j => new { j.Id, j.LedgerId }).IsUnique();
        builder.HasOne<JournalEntry>().WithMany().HasForeignKey(j => j.ReversesJournalId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(j => j.AccountingDate).HasColumnName("accounting_date");
        builder.Property(j => j.Description).HasColumnName("description").HasMaxLength(500).IsRequired();
        builder.Property(j => j.SourceModule).HasColumnName("source_module").HasMaxLength(50);
        builder.Property(j => j.SourceDocumentId).HasColumnName("source_document_id").HasMaxLength(200);
        builder.Property(j => j.Status).HasColumnName("status").HasConversion<string>().HasMaxLength(20);
        builder.Property(j => j.PostedAt).HasColumnName("posted_at");
        builder.Property(j => j.PostedBy).HasColumnName("posted_by").HasMaxLength(200);
        // One effect per source document; compensations have a distinct retained identity.
        builder.HasIndex(j => new { j.LedgerId, j.SourceModule, j.SourceDocumentId, j.SourceEffect }).IsUnique()
            .HasFilter("source_module IS NOT NULL");
        builder.HasIndex(j => j.AccountingDate);
        // Composite ownership FKs are deployment constraints; EF fixes up this aggregate by immutable UUID.
        builder.HasMany(j => j.Postings).WithOne().HasForeignKey(p => p.JournalEntryId).OnDelete(DeleteBehavior.Restrict);
        builder.Navigation(j => j.Postings).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class PostingConfiguration : IEntityTypeConfiguration<Posting>
{
    public void Configure(EntityTypeBuilder<Posting> builder)
    {
        builder.ToTable("postings", table =>
        {
            table.HasCheckConstraint("ck_postings_amount", "(debit > 0 AND credit = 0) OR (credit > 0 AND debit = 0)");
            table.HasCheckConstraint("ck_postings_line_number", "line_number > 0");
        });
        GlColumns.Configure(builder);
        builder.Property(p => p.DimensionSetId).HasColumnName("dimension_set_id");
        builder.HasOne<DimensionSet>().WithMany().HasForeignKey(p => p.DimensionSetId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(p => p.ChartOfAccountsId).HasColumnName("chart_of_accounts_id");
        builder.Property(p => p.JournalEntryId).HasColumnName("journal_entry_id");
        builder.Property(p => p.AccountId).HasColumnName("account_id");
        builder.Property(p => p.LineNumber).HasColumnName("line_number");
        builder.Property(p => p.Debit).HasColumnName("debit").HasPrecision(19, 2);
        builder.Property(p => p.Credit).HasColumnName("credit").HasPrecision(19, 2);
        builder.HasIndex(p => new { p.JournalEntryId, p.LineNumber }).IsUnique();
        builder.HasOne<Account>().WithMany().HasForeignKey(p => p.AccountId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal static class GlColumns
{
    internal static void Configure<T>(EntityTypeBuilder<T> builder) where T : Entity<Guid>
    {
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(e => e.CreatedAt).HasColumnName("created_at");
        builder.Property(e => e.CreatedBy).HasColumnName("created_by");
        builder.Property(e => e.ModifiedAt).HasColumnName("modified_at");
        builder.Property(e => e.ModifiedBy).HasColumnName("modified_by");
        builder.Property(e => e.Version).HasColumnName("version");
    }
}
