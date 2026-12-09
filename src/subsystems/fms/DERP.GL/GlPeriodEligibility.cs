using Microsoft.EntityFrameworkCore;

namespace DERP.GL;

internal static class GlPeriodEligibility
{
    internal static string? Error(DateOnly date, LedgerPeriod? period, JournalPostingIntent intent = JournalPostingIntent.Standard) => period?.Status switch
    {
        null => $"Accounting year {date.Year} is not configured. Create it in Finance → Accounting periods or with 'gl period create-year --year {date.Year}'.",
        AccountingPeriodStatus.Open => null,
        AccountingPeriodStatus.Restricted when intent == JournalPostingIntent.Adjustment => null,
        AccountingPeriodStatus.Restricted => $"{period.Label} is restricted. Only authorized adjustment-intent journals may be posted.",
        AccountingPeriodStatus.Future => $"{period.Label} is future. Explicitly open the accounting period before posting.",
        AccountingPeriodStatus.Closed => $"{period.Label} is closed. Reopen the accounting period with a reason before posting.",
        _ => $"{period.Label} is permanently closed. It cannot be reopened or accept postings."
    };

    internal static async Task<string?> Preview(GlDbContext db, DateOnly date, CancellationToken ct,
        Guid ledgerId = default, JournalPostingIntent intent = JournalPostingIntent.Standard) =>
        Error(date, await db.AccountingPeriods.AsNoTracking().SingleOrDefaultAsync(p =>
            p.Year == date.Year && p.Month == date.Month && (ledgerId == Guid.Empty || p.LedgerId == ledgerId), ct), intent);

    internal static async Task LockAndValidate(GlDbContext db, IEnumerable<JournalEntry> journals, CancellationToken ct)
    {
        foreach (var group in journals.GroupBy(j => new { j.LedgerId, j.AccountingDate.Year, j.AccountingDate.Month })
            .OrderBy(g => g.Key.LedgerId).ThenBy(g => g.Key.Year).ThenBy(g => g.Key.Month))
        {
            // Always use the locked database state, never a tracked stale period.
            var key = group.Key;
            var period = await db.AccountingPeriods.FromSqlInterpolated(
                $"SELECT * FROM gl.accounting_periods WHERE ledger_id = {key.LedgerId} AND year = {key.Year} AND month = {key.Month} FOR SHARE")
                .AsNoTracking().SingleOrDefaultAsync(ct);
            foreach (var journal in group)
                if (Error(journal.AccountingDate, period, journal.PostingIntent) is { } error) throw new InvalidOperationException(error);
        }
    }
}
