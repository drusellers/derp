using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DERP.GL;

internal sealed class FiscalYearConfiguration : IEntityTypeConfiguration<FiscalYear>
{
    public void Configure(EntityTypeBuilder<FiscalYear> b)
    {
        GlColumns.Configure(b);
        b.ToTable("fiscal_years", t => t.HasCheckConstraint("ck_fiscal_years_year", "year BETWEEN 1 AND 9999"));
        b.Property(e => e.FiscalCalendarId).HasColumnName("fiscal_calendar_id");
        b.Property(e => e.Year).HasColumnName("year");
        b.HasAlternateKey(e => new { e.Id, e.FiscalCalendarId, e.Year });
        b.HasIndex(e => new { e.FiscalCalendarId, e.Year }).IsUnique();
        b.HasOne<FiscalCalendar>().WithMany().HasForeignKey(e => e.FiscalCalendarId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class FiscalPeriodConfiguration : IEntityTypeConfiguration<FiscalPeriod>
{
    public void Configure(EntityTypeBuilder<FiscalPeriod> b)
    {
        GlColumns.Configure(b);
        b.ToTable("fiscal_periods", t => t.HasCheckConstraint("ck_fiscal_periods_calendar",
            "year BETWEEN 1 AND 9999 AND month BETWEEN 1 AND 12 AND (start_date = make_date(year, month, 1) OR (year = 1 AND month = 1 AND start_date = '-infinity'::date)) AND (end_date = (make_date(year, month, 1) + interval '1 month - 1 day')::date OR (year = 9999 AND month = 12 AND end_date = 'infinity'::date))"));
        b.Property(e => e.FiscalYearId).HasColumnName("fiscal_year_id");
        b.Property(e => e.FiscalCalendarId).HasColumnName("fiscal_calendar_id");
        b.Property(e => e.Year).HasColumnName("year"); b.Property(e => e.Month).HasColumnName("month");
        b.Property(e => e.StartDate).HasColumnName("start_date"); b.Property(e => e.EndDate).HasColumnName("end_date");
        b.HasAlternateKey(e => new { e.Id, e.FiscalCalendarId, e.Year, e.Month, e.StartDate, e.EndDate });
        b.HasIndex(e => new { e.FiscalYearId, e.Month }).IsUnique();
        b.HasOne<FiscalYear>().WithMany().HasForeignKey(e => new { e.FiscalYearId, e.FiscalCalendarId, e.Year })
            .HasPrincipalKey(e => new { e.Id, e.FiscalCalendarId, e.Year }).OnDelete(DeleteBehavior.Restrict);
    }
}
