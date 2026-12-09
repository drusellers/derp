using DERP.Data;

namespace DERP.GL;

public enum AccountingPeriodStatus { Open = 0, Closed = 1, Future = 2, Restricted = 3, PermanentlyClosed = 4 }

/// <summary>Ledger-specific status of a fiscal month. Historical accounting_periods storage is retained.</summary>
public sealed class LedgerPeriod : Entity<Guid>
{
    private LedgerPeriod() { }

    internal LedgerPeriod(Ledger ledger, FiscalPeriod period)
    {
        Id = Guid.NewGuid(); LedgerId = ledger.Id; FiscalCalendarId = ledger.FiscalCalendarId; FiscalPeriodId = period.Id;
        StartDate = period.StartDate; EndDate = period.EndDate; Year = period.Year; Month = period.Month;
    }

    public Guid LedgerId { get; private set; }
    public Guid FiscalCalendarId { get; private set; }
    public Guid FiscalPeriodId { get; private set; }
    public int Year { get; private set; }
    public int Month { get; private set; }
    public DateOnly StartDate { get; private set; }
    public DateOnly EndDate { get; private set; }
    public AccountingPeriodStatus Status { get; private set; } = AccountingPeriodStatus.Future;
    public string Label => StartDate.ToString("MMMM yyyy", System.Globalization.CultureInfo.InvariantCulture);

    internal void Transition(AccountingPeriodStatus status)
    {
        if (!GlPeriodDecisions.Allows(Status, status))
            throw new InvalidOperationException("The period is already in the requested state.");
        Status = status;
        Version = Guid.NewGuid();
    }
}
