using Microsoft.EntityFrameworkCore;

namespace DERP.GL;

internal static class GlPeriodEligibility
{
    internal static string? Error(DateOnly date, AccountingPeriod? period) => period is null
        ? $"Accounting year {date.Year} is not configured. Create it in Finance → Accounting periods or with 'gl period create-year --year {date.Year}'."
        : period.Status == AccountingPeriodStatus.Closed
            ? $"{period.Label} is closed. Reopen the accounting period with a reason before posting."
            : null;

    internal static async Task<string?> Preview(GlDbContext db, DateOnly date, CancellationToken ct) =>
        Error(date, await db.AccountingPeriods.AsNoTracking().SingleOrDefaultAsync(p => p.Year == date.Year && p.Month == date.Month, ct));

    internal static async Task LockAndValidate(GlDbContext db, IEnumerable<DateOnly> dates, CancellationToken ct)
    {
        foreach (var date in dates.Select(d => new DateOnly(d.Year, d.Month, 1)).Distinct().Order())
        {
            // No tracked period may replace the locked database snapshot with a stale status.
            var period = await db.AccountingPeriods.FromSqlInterpolated(
                $"SELECT * FROM gl.accounting_periods WHERE year = {date.Year} AND month = {date.Month} FOR SHARE")
                .AsNoTracking().SingleOrDefaultAsync(ct);
            if (Error(date, period) is { } error) throw new InvalidOperationException(error);
        }
    }
}
