using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DERP.GL;

internal sealed class AccountingPeriodConfiguration : IEntityTypeConfiguration<LedgerPeriod>
{
    public void Configure(EntityTypeBuilder<LedgerPeriod> builder)
    {
        builder.ToTable("accounting_periods", table =>
        {
            table.HasCheckConstraint("ck_accounting_periods_calendar",
                "year BETWEEN 1 AND 9999 AND month BETWEEN 1 AND 12 AND (start_date = make_date(year, month, 1) OR (year = 1 AND month = 1 AND start_date = '-infinity'::date)) AND (end_date = (make_date(year, month, 1) + interval '1 month - 1 day')::date OR (year = 9999 AND month = 12 AND end_date = 'infinity'::date))");
            table.HasCheckConstraint("ck_accounting_periods_status", "status IN ('Future', 'Open', 'Restricted', 'Closed', 'PermanentlyClosed')");
        });
        GlColumns.Configure(builder);
        builder.Property(p => p.LedgerId).HasColumnName("ledger_id");
        builder.Property(p => p.FiscalCalendarId).HasColumnName("fiscal_calendar_id");
        builder.Property(p => p.FiscalPeriodId).HasColumnName("fiscal_period_id");
        builder.HasOne<Ledger>().WithMany().HasForeignKey(p => new { p.LedgerId, p.FiscalCalendarId })
            .HasPrincipalKey(l => new { l.Id, l.FiscalCalendarId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<FiscalPeriod>().WithMany().HasForeignKey(p => new { p.FiscalPeriodId, p.FiscalCalendarId, p.Year, p.Month, p.StartDate, p.EndDate })
            .HasPrincipalKey(p => new { p.Id, p.FiscalCalendarId, p.Year, p.Month, p.StartDate, p.EndDate }).OnDelete(DeleteBehavior.Restrict);
        builder.Property(p => p.Year).HasColumnName("year");
        builder.Property(p => p.Month).HasColumnName("month");
        builder.Property(p => p.StartDate).HasColumnName("start_date");
        builder.Property(p => p.EndDate).HasColumnName("end_date");
        builder.Property(p => p.Status).HasColumnName("status").HasConversion<string>().HasMaxLength(20);
        builder.Ignore(p => p.Label);
        builder.HasIndex(p => new { p.LedgerId, p.Year, p.Month }).IsUnique();
    }
}

internal sealed class PeriodOperationConfiguration : IEntityTypeConfiguration<PeriodOperation>
{
    public void Configure(EntityTypeBuilder<PeriodOperation> builder)
    {
        builder.ToTable("period_operations", table =>
        {
            table.HasCheckConstraint("ck_period_operations_values", "year BETWEEN 1 AND 9999 AND btrim(actor) <> '' AND btrim(reason) <> ''");
            table.HasCheckConstraint("ck_period_operations_transition", "(operation = 'CreateYear' AND period_id IS NULL AND before IS NULL AND after IN ('Open', 'Future') AND resulting_version IS NULL) OR (period_id IS NOT NULL AND resulting_version IS NOT NULL AND before IS NOT NULL AND ((operation = 'OpenPeriod' AND before IN ('Future', 'Restricted') AND after = 'Open') OR (operation = 'RestrictPeriod' AND before = 'Open' AND after = 'Restricted') OR (operation = 'ClosePeriod' AND before IN ('Open', 'Restricted') AND after = 'Closed') OR (operation = 'ReopenPeriod' AND before = 'Closed' AND after = 'Open') OR (operation = 'PermanentlyClosePeriod' AND before = 'Closed' AND after = 'PermanentlyClosed')))");
        });
        GlColumns.Configure(builder);
        builder.Property(p => p.Sequence).HasColumnName("sequence").UseIdentityAlwaysColumn();
        builder.HasIndex(p => p.Sequence).IsUnique();
        builder.Property(p => p.Year).HasColumnName("year");
        builder.Property(p => p.PeriodId).HasColumnName("period_id");
        builder.Property(p => p.Operation).HasColumnName("operation").HasMaxLength(30);
        builder.Property(p => p.Request).HasColumnName("request").HasColumnType("jsonb");
        builder.Property(p => p.Actor).HasColumnName("actor").HasMaxLength(200);
        builder.Property(p => p.OccurredAt).HasColumnName("occurred_at");
        builder.Property(p => p.Reason).HasColumnName("reason").HasMaxLength(500);
        builder.Property(p => p.Before).HasColumnName("before").HasConversion<string>().HasMaxLength(20);
        builder.Property(p => p.After).HasColumnName("after").HasConversion<string>().HasMaxLength(20);
        builder.Property(p => p.ResultingVersion).HasColumnName("resulting_version");
        builder.Property(p => p.EvaluationJson).HasColumnName("evaluation").HasColumnType("jsonb");
        builder.Ignore(p => p.Evaluation);
        builder.HasIndex(p => new { p.Year, p.Sequence });
        builder.HasOne<LedgerPeriod>().WithMany().HasForeignKey(p => p.PeriodId).OnDelete(DeleteBehavior.Restrict);
    }
}
