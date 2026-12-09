using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DERP.GL;

internal sealed class LegalEntityConfiguration : IEntityTypeConfiguration<LegalEntity>
{
    public void Configure(EntityTypeBuilder<LegalEntity> b)
    {
        GlColumns.Configure(b);
        b.ToTable("legal_entities", t => t.HasCheckConstraint("ck_legal_entities_name", "btrim(name) <> ''"));
        b.Property(e => e.Name).HasColumnName("name").HasMaxLength(200);
        b.Property(e => e.IsActive).HasColumnName("is_active");
        b.HasIndex(e => e.IsActive).IsUnique().HasFilter("is_active");
    }
}

internal sealed class ChartOfAccountsConfiguration : IEntityTypeConfiguration<ChartOfAccounts>
{
    public void Configure(EntityTypeBuilder<ChartOfAccounts> b)
    {
        GlColumns.Configure(b);
        b.ToTable("charts_of_accounts", t => t.HasCheckConstraint("ck_charts_name", "btrim(name) <> ''"));
        b.Property(e => e.LegalEntityId).HasColumnName("legal_entity_id");
        b.Property(e => e.Name).HasColumnName("name").HasMaxLength(200);
        b.HasAlternateKey(e => new { e.Id, e.LegalEntityId });
        b.HasOne<LegalEntity>().WithMany().HasForeignKey(e => e.LegalEntityId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class FiscalCalendarConfiguration : IEntityTypeConfiguration<FiscalCalendar>
{
    public void Configure(EntityTypeBuilder<FiscalCalendar> b)
    {
        GlColumns.Configure(b);
        b.ToTable("fiscal_calendars", t =>
        {
            t.HasCheckConstraint("ck_fiscal_calendars_name", "btrim(name) <> ''");
            t.HasCheckConstraint("ck_fiscal_calendars_kind", "kind = 'CalendarMonths'");
        });
        b.Property(e => e.LegalEntityId).HasColumnName("legal_entity_id");
        b.Property(e => e.Name).HasColumnName("name").HasMaxLength(200);
        b.Property(e => e.Kind).HasColumnName("kind").HasMaxLength(30);
        b.HasAlternateKey(e => new { e.Id, e.LegalEntityId });
        b.HasOne<LegalEntity>().WithMany().HasForeignKey(e => e.LegalEntityId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class LedgerConfiguration : IEntityTypeConfiguration<Ledger>
{
    public void Configure(EntityTypeBuilder<Ledger> b)
    {
        GlColumns.Configure(b);
        b.ToTable("ledgers", t =>
        {
            t.HasCheckConstraint("ck_ledgers_name", "btrim(name) <> '' AND btrim(accounting_policy) <> ''");
            t.HasCheckConstraint("ck_ledgers_currency_basis", "functional_currency = 'USD' AND accounting_basis = 'Accrual'");
        });
        b.Property(e => e.LegalEntityId).HasColumnName("legal_entity_id");
        b.Property(e => e.ChartOfAccountsId).HasColumnName("chart_of_accounts_id");
        b.Property(e => e.FiscalCalendarId).HasColumnName("fiscal_calendar_id");
        b.Property(e => e.Name).HasColumnName("name").HasMaxLength(200);
        b.Property(e => e.FunctionalCurrency).HasColumnName("functional_currency").HasMaxLength(3);
        b.Property(e => e.AccountingBasis).HasColumnName("accounting_basis").HasMaxLength(20);
        b.Property(e => e.AccountingPolicy).HasColumnName("accounting_policy").HasMaxLength(200);
        b.Property(e => e.IsPrimary).HasColumnName("is_primary");
        b.HasIndex(e => e.LegalEntityId).IsUnique().HasFilter("is_primary");
        b.HasAlternateKey(e => new { e.Id, e.ChartOfAccountsId });
        b.HasAlternateKey(e => new { e.Id, e.FiscalCalendarId });
        b.HasOne<LegalEntity>().WithMany().HasForeignKey(e => e.LegalEntityId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ChartOfAccounts>().WithMany().HasForeignKey(e => new { e.ChartOfAccountsId, e.LegalEntityId })
            .HasPrincipalKey(e => new { e.Id, e.LegalEntityId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<FiscalCalendar>().WithMany().HasForeignKey(e => new { e.FiscalCalendarId, e.LegalEntityId })
            .HasPrincipalKey(e => new { e.Id, e.LegalEntityId }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class FinancialBooksOperationConfiguration : IEntityTypeConfiguration<FinancialBooksOperation>
{
    public void Configure(EntityTypeBuilder<FinancialBooksOperation> b)
    {
        GlColumns.Configure(b);
        b.ToTable("financial_books_operations", t => t.HasCheckConstraint("ck_financial_books_actor", "btrim(actor) <> ''"));
        b.Property(e => e.LedgerId).HasColumnName("ledger_id");
        b.Property(e => e.Request).HasColumnName("request").HasColumnType("jsonb");
        b.Property(e => e.Actor).HasColumnName("actor").HasMaxLength(200);
        b.Property(e => e.OccurredAt).HasColumnName("occurred_at");
        b.HasOne<Ledger>().WithMany().HasForeignKey(e => e.LedgerId).OnDelete(DeleteBehavior.Restrict);
    }
}
