using System.Data;
using DERP.Abstractions.Runtime;
using DERP.ModuleDeclarations;
using Microsoft.EntityFrameworkCore;

namespace DERP.GL;

public sealed record AccountBalance(Guid AccountId, string Number, string Name, AccountType Type,
    decimal Debit, decimal Credit, decimal SignedBalance, decimal DebitBalance, decimal CreditBalance);
public sealed record TrialBalance(DateOnly AsOf, IReadOnlyList<AccountBalance> Accounts,
    decimal TotalDebit, decimal TotalCredit);
public sealed record LedgerLine(DateOnly Date, Guid JournalId, int LineNumber, string Description,
    string? SourceModule, string? SourceDocumentId, decimal Debit, decimal Credit, decimal RunningBalance);
public sealed record AccountLedger(string Number, DateOnly From, DateOnly To, decimal OpeningBalance,
    IReadOnlyList<LedgerLine> Lines, decimal ClosingBalance);

/// <summary>Read-only identity/version evidence; does not certify the entire chart.</summary>
public sealed record GlSetupReference(Guid Id, string Number, string Name, bool IsActive, Guid Version);

/// <summary>Posted-only inquiry by accounting date. Signed balances are debit minus credit.</summary>
public sealed class GlReports(GlDbContext db)
{
    public async Task<GlSetupReference> SetupReference(Guid id, CancellationToken ct = default) =>
        await db.Accounts.AsNoTracking().Where(a => a.Id == id)
            .Select(a => new GlSetupReference(a.Id, a.Number, a.Name, a.IsActive, a.Version)).SingleOrDefaultAsync(ct)
        ?? throw new KeyNotFoundException("GL account was not found.");

    public async Task<TrialBalance> TrialBalanceAsync(DateOnly asOf, CancellationToken cancellationToken = default, Guid? dimensionSetId = null)
    {
        using var execution = OperationExecution.BeginOperation(GLModule.QualifiedKey, GLPublicSurface.TrialBalanceOperation);
        return await TrialBalanceSnapshot(asOf, dimensionSetId, cancellationToken);
    }

    private Task<TrialBalance> TrialBalanceSnapshot(DateOnly asOf, Guid? dimensionSetId, CancellationToken cancellationToken) =>
        db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
    {
        // One snapshot for account labels and all movements; no mutable balance cache.
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
        var accounts = await db.Accounts.AsNoTracking().OrderBy(a => a.Number).ToListAsync(cancellationToken);
        var totals = await Posted(asOf).Where(p => dimensionSetId == null || p.DimensionSetId == dimensionSetId).GroupBy(p => p.AccountId)
            .Select(g => new { Id = g.Key, Debit = g.Sum(p => p.Debit), Credit = g.Sum(p => p.Credit) })
            .ToDictionaryAsync(p => p.Id, cancellationToken);
        var balances = accounts.Select(a =>
        {
            totals.TryGetValue(a.Id, out var total);
            return Balance(a, total?.Debit ?? 0, total?.Credit ?? 0);
        }).ToArray();
        await transaction.CommitAsync(cancellationToken);
        return new TrialBalance(asOf, balances, balances.Sum(a => a.DebitBalance), balances.Sum(a => a.CreditBalance));
    });

    public async Task<AccountBalance> BalanceAsync(string number, DateOnly asOf, CancellationToken cancellationToken = default)
    {
        var trial = await TrialBalanceAsync(asOf, cancellationToken);
        return trial.Accounts.SingleOrDefault(a => a.Number == number)
            ?? throw new KeyNotFoundException($"Account '{number}' was not found.");
    }

    public Task<AccountLedger> LedgerAsync(string number, DateOnly from, DateOnly to,
        CancellationToken cancellationToken = default, Guid? dimensionSetId = null) =>
        db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
    {
        if (from > to) throw new ArgumentException("--from must not be after --to.");
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
        var account = await db.Accounts.AsNoTracking().SingleOrDefaultAsync(a => a.Number == number, cancellationToken)
            ?? throw new KeyNotFoundException($"Account '{number}' was not found.");
        var movements = from posting in db.Postings.AsNoTracking()
                        join journal in db.JournalEntries.AsNoTracking() on posting.JournalEntryId equals journal.Id
                        where posting.AccountId == account.Id && (dimensionSetId == null || posting.DimensionSetId == dimensionSetId) && journal.Status == JournalEntryStatus.Posted
                            && journal.AccountingDate <= to
                        select new { Journal = journal, Posting = posting };
        var opening = await movements.Where(m => m.Journal.AccountingDate < from)
            .SumAsync(m => m.Posting.Debit - m.Posting.Credit, cancellationToken);
        var rows = await movements.Where(m => m.Journal.AccountingDate >= from)
            .OrderBy(m => m.Journal.AccountingDate).ThenBy(m => m.Journal.Id).ThenBy(m => m.Posting.LineNumber)
            .Select(m => new { m.Journal.AccountingDate, m.Journal.Id, m.Posting.LineNumber,
                m.Journal.Description, m.Journal.SourceModule, m.Journal.SourceDocumentId, m.Posting.Debit, m.Posting.Credit })
            .Take(200).ToListAsync(cancellationToken);
        var closing = await movements.SumAsync(m => m.Posting.Debit - m.Posting.Credit, cancellationToken);
        var running = opening;
        var lines = rows.Select(m => new LedgerLine(m.AccountingDate, m.Id, m.LineNumber, m.Description,
            m.SourceModule, m.SourceDocumentId, m.Debit, m.Credit, running += m.Debit - m.Credit)).ToArray();
        await transaction.CommitAsync(cancellationToken);
        return new AccountLedger(number, from, to, opening, lines, closing);
    });

    private IQueryable<Posting> Posted(DateOnly asOf) =>
        from posting in db.Postings.AsNoTracking()
        join journal in db.JournalEntries.AsNoTracking() on posting.JournalEntryId equals journal.Id
        where journal.Status == JournalEntryStatus.Posted && journal.AccountingDate <= asOf
        select posting;

    private static AccountBalance Balance(Account account, decimal debit, decimal credit) =>
        new(account.Id, account.Number, account.Name, account.Type, debit, credit, debit - credit,
            Math.Max(debit - credit, 0), Math.Max(credit - debit, 0));
}
