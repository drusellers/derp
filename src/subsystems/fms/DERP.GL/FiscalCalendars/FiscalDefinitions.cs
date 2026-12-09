using DERP.Data;

namespace DERP.GL;

public sealed class FiscalYear : Entity<Guid>
{
    private FiscalYear() { }
    internal FiscalYear(Guid calendarId, int year)
    {
        GlPeriodOperations.ValidateYear(year);
        Id = Guid.NewGuid(); FiscalCalendarId = calendarId; Year = year;
    }
    public Guid FiscalCalendarId { get; private set; }
    public int Year { get; private set; }
}

/// <summary>Immutable month definition shared by a calendar; posting status belongs to LedgerPeriod.</summary>
public sealed class FiscalPeriod : Entity<Guid>
{
    private FiscalPeriod() { }
    internal FiscalPeriod(FiscalYear year, int month)
    {
        Id = Guid.NewGuid(); FiscalYearId = year.Id; FiscalCalendarId = year.FiscalCalendarId;
        Year = year.Year; Month = month;
        StartDate = new(Year, month, 1); EndDate = new(Year, month, DateTime.DaysInMonth(Year, month));
    }
    public Guid FiscalYearId { get; private set; }
    public Guid FiscalCalendarId { get; private set; }
    public int Year { get; private set; }
    public int Month { get; private set; }
    public DateOnly StartDate { get; private set; }
    public DateOnly EndDate { get; private set; }
}
