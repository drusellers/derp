using Microsoft.EntityFrameworkCore;

namespace DERP.GL;

public sealed record JournalValidation(Guid JournalId, bool CanPost, decimal Debit, decimal Credit,
    decimal Difference, IReadOnlyList<string> Errors);

/// <summary>Read-only posting preview. Execution still rechecks all rules at the save boundary.</summary>
public sealed class GlJournalOperations(GlDbContext db)
{
    public async Task<JournalValidation> ValidateAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var journal = await db.JournalEntries.AsNoTracking().Include(j => j.Postings)
            .SingleOrDefaultAsync(j => j.Id == id, cancellationToken)
            ?? throw new KeyNotFoundException($"Journal '{id}' was not found.");
        var errors = new List<string>();
        if (journal.Status is not (JournalEntryStatus.Draft or JournalEntryStatus.Validated))
            errors.Add("The journal entry is already posted.");
        try { journal.ValidateBalance(); }
        catch (InvalidOperationException exception) { errors.Add(exception.Message); }
        var ids = journal.Postings.Select(p => p.AccountId).Distinct().ToArray();
        var active = await db.Accounts.Where(a => ids.Contains(a.Id) && a.IsActive)
            .Select(a => a.Id).ToListAsync(cancellationToken);
        foreach (var idMissing in ids.Except(active))
            errors.Add($"Account '{idMissing}' does not exist or is inactive.");
        if (journal.Status is JournalEntryStatus.Draft or JournalEntryStatus.Validated
            && await GlPeriodEligibility.Preview(db, journal.AccountingDate, cancellationToken, journal.LedgerId, journal.PostingIntent) is { } periodError)
            errors.Add(periodError);
        var setIds = journal.Postings.Where(p => p.DimensionSetId != null).Select(p => p.DimensionSetId!.Value).Distinct().ToArray();
        if (await db.DimensionSets.CountAsync(s => setIds.Contains(s.Id) && s.LedgerId == journal.LedgerId, cancellationToken) != setIds.Length)
            errors.Add("Choose existing dimension sets owned by this ledger.");
        if (await (from m in db.DimensionSetMembers join v in db.FinancialDimensionValues on m.ValueId equals v.Id
            join d in db.FinancialDimensions on m.DimensionId equals d.Id where setIds.Contains(m.DimensionSetId) && (!v.IsActive || !d.IsActive) select m.Id).AnyAsync(cancellationToken))
            errors.Add("New posting requires active dimensions and values.");
        var debit = journal.Postings.Sum(p => p.Debit);
        var credit = journal.Postings.Sum(p => p.Credit);
        return new(journal.Id, errors.Count == 0, debit, credit, debit - credit, errors);
    }
}
