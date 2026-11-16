using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DERP.GL;

internal sealed class AccountingPeriodConfiguration : IEntityTypeConfiguration<AccountingPeriod>
{
    public void Configure(EntityTypeBuilder<AccountingPeriod> builder)
    {
        builder.ToTable("accounting_periods", table =>
        {
            table.HasCheckConstraint("ck_accounting_periods_calendar",
                "year BETWEEN 1 AND 9999 AND month BETWEEN 1 AND 12 AND (start_date = make_date(year, month, 1) OR (year = 1 AND month = 1 AND start_date = '-infinity'::date)) AND (end_date = (make_date(year, month, 1) + interval '1 month - 1 day')::date OR (year = 9999 AND month = 12 AND end_date = 'infinity'::date))");
            table.HasCheckConstraint("ck_accounting_periods_status", "status IN ('Open', 'Closed')");
        });
        GlColumns.Configure(builder);
        builder.Property(p => p.Year).HasColumnName("year");
        builder.Property(p => p.Month).HasColumnName("month");
        builder.Property(p => p.StartDate).HasColumnName("start_date");
        builder.Property(p => p.EndDate).HasColumnName("end_date");
        builder.Property(p => p.Status).HasColumnName("status").HasConversion<string>().HasMaxLength(20);
        builder.Ignore(p => p.Label);
        builder.HasIndex(p => new { p.Year, p.Month }).IsUnique();
    }
}

internal sealed class PeriodOperationConfiguration : IEntityTypeConfiguration<PeriodOperation>
{
    public void Configure(EntityTypeBuilder<PeriodOperation> builder)
    {
        builder.ToTable("period_operations", table =>
        {
            table.HasCheckConstraint("ck_period_operations_values", "year BETWEEN 1 AND 9999 AND btrim(actor) <> '' AND btrim(reason) <> ''");
            table.HasCheckConstraint("ck_period_operations_transition", "(operation = 'CreateYear' AND period_id IS NULL AND before IS NULL AND after = 'Open' AND resulting_version IS NULL) OR (operation = 'ClosePeriod' AND period_id IS NOT NULL AND before IS NOT NULL AND before = 'Open' AND after = 'Closed' AND resulting_version IS NOT NULL) OR (operation = 'ReopenPeriod' AND period_id IS NOT NULL AND before IS NOT NULL AND before = 'Closed' AND after = 'Open' AND resulting_version IS NOT NULL)");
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
        builder.HasOne<AccountingPeriod>().WithMany().HasForeignKey(p => p.PeriodId).OnDelete(DeleteBehavior.Restrict);
    }
}
