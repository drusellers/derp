using DERP.Data;

namespace DERP.GL;

public enum AccountingPeriodStatus { Open, Closed }

/// <summary>A fixed calendar month. Only period operations may persist calendar/state changes.</summary>
public sealed class AccountingPeriod : Entity<Guid>
{
    private AccountingPeriod() { }

    internal AccountingPeriod(int year, int month)
    {
        Id = Guid.NewGuid();
        StartDate = new DateOnly(year, month, 1);
        EndDate = new DateOnly(year, month, DateTime.DaysInMonth(year, month));
        Year = year;
        Month = month;
    }

    public int Year { get; private set; }
    public int Month { get; private set; }
    public DateOnly StartDate { get; private set; }
    public DateOnly EndDate { get; private set; }
    public AccountingPeriodStatus Status { get; private set; }
    public string Label => StartDate.ToString("MMMM yyyy", System.Globalization.CultureInfo.InvariantCulture);

    internal void Transition(AccountingPeriodStatus status)
    {
        if (!Enum.IsDefined(status) || status == Status)
            throw new InvalidOperationException("The period is already in the requested state.");
        Status = status;
        Version = Guid.NewGuid();
    }
}
