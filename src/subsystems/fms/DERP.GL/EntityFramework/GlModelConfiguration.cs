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
        builder.Property(a => a.Number).HasColumnName("number").HasMaxLength(50).IsRequired();
        builder.Property(a => a.Name).HasColumnName("name").HasMaxLength(200).IsRequired();
        builder.Property(a => a.Type).HasColumnName("type").HasConversion<string>().HasMaxLength(20);
        builder.Property(a => a.IsActive).HasColumnName("is_active");
        builder.HasIndex(a => a.Number).IsUnique();
    }
}

internal sealed class JournalEntryConfiguration : IEntityTypeConfiguration<JournalEntry>
{
    public void Configure(EntityTypeBuilder<JournalEntry> builder)
    {
        builder.ToTable("journal_entries", table =>
        {
            table.HasCheckConstraint("ck_journal_entries_status",
                "(status = 'Draft' AND posted_at IS NULL AND posted_by IS NULL) OR (status = 'Posted' AND posted_at IS NOT NULL AND btrim(posted_by) <> '' AND posted_by IS NOT NULL)");
            table.HasCheckConstraint("ck_journal_entries_source",
                "(source_module IS NULL AND source_document_id IS NULL) OR (source_module IS NOT NULL AND source_document_id IS NOT NULL AND btrim(source_module) <> '' AND btrim(source_document_id) <> '')");
            table.HasCheckConstraint("ck_journal_entries_description", "btrim(description) <> ''");
        });
        GlColumns.Configure(builder);
        builder.Property(j => j.AccountingDate).HasColumnName("accounting_date");
        builder.Property(j => j.Description).HasColumnName("description").HasMaxLength(500).IsRequired();
        builder.Property(j => j.SourceModule).HasColumnName("source_module").HasMaxLength(50);
        builder.Property(j => j.SourceDocumentId).HasColumnName("source_document_id").HasMaxLength(200);
        builder.Property(j => j.Status).HasColumnName("status").HasConversion<string>().HasMaxLength(20);
        builder.Property(j => j.PostedAt).HasColumnName("posted_at");
        builder.Property(j => j.PostedBy).HasColumnName("posted_by").HasMaxLength(200);
        // One GL document per source accounting document in this initial slice.
        builder.HasIndex(j => new { j.SourceModule, j.SourceDocumentId }).IsUnique()
            .HasFilter("source_module IS NOT NULL");
        builder.HasIndex(j => j.AccountingDate);
        builder.HasMany(j => j.Postings).WithOne().HasForeignKey(p => p.JournalEntryId)
            .OnDelete(DeleteBehavior.Restrict);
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
