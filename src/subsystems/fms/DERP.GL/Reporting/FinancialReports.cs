using System.Data;
using DERP.Abstractions;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DERP.GL;
public sealed record FinancialReportFilter(Guid LedgerId, DateOnly From, DateOnly To, Guid? DimensionSetId = null,
    Guid? AccountId = null, string Kind = "all", int Limit = 100, int Offset = 0);
public sealed record StatementAccount(Guid AccountId, string Number, string Name, AccountType Type, decimal Amount);
public sealed record IncomeStatement(FinancialContext Context, DateOnly From, DateOnly To, Guid? DimensionSetId,
    IReadOnlyList<StatementAccount> Accounts, decimal Revenue, decimal Expenses, decimal NetIncome);
public sealed record BalanceSheet(FinancialContext Context, DateOnly AsOf, Guid? DimensionSetId, IReadOnlyList<StatementAccount> Accounts,
    decimal Assets, decimal Liabilities, decimal Equity, decimal CurrentYearEarnings, decimal UnclosedPriorYearEarnings)
{ public decimal Difference => Assets - Liabilities - Equity - CurrentYearEarnings - UnclosedPriorYearEarnings; }
public sealed record FinancialPostingLine(Guid JournalId, int LineNumber, Guid AccountId, string AccountNumber, string AccountName,
    AccountType AccountType, DateOnly Date, string Description, Guid DimensionSetId, string? SourceModule, string? SourceDocumentId, decimal Debit, decimal Credit);
public sealed record GeneralLedgerDetail(FinancialContext Context, FinancialReportFilter Filter, IReadOnlyList<FinancialPostingLine> Lines, bool HasMore);
public sealed record AccountActivity(FinancialContext Context, FinancialReportFilter Filter, Account Account,
    decimal OpeningBalance, decimal DebitMovement, decimal CreditMovement, decimal ClosingBalance, IReadOnlyList<FinancialPostingLine> Lines, bool HasMore);

/// <summary>Authorized posted-only inquiries, one repeatable-read snapshot per report; cache is never financial truth.</summary>
public sealed class FinancialReports(NpgsqlDataSource source, IOperationAuthorizer authorizer)
{
    private sealed class Movement
    {
        public JournalEntry Journal { get; set; } = null!;
        public Posting Posting { get; set; } = null!;
        public Account Account { get; set; } = null!;
    }
    private static IQueryable<Movement> Rows(GlDbContext db, FinancialReportFilter f) =>
        from p in db.Postings.AsNoTracking() join j in db.JournalEntries.AsNoTracking() on p.JournalEntryId equals j.Id
        join a in db.Accounts.AsNoTracking() on p.AccountId equals a.Id
        where j.Status == JournalEntryStatus.Posted && j.LedgerId == f.LedgerId && j.AccountingDate <= f.To
            && (f.DimensionSetId == null || p.DimensionSetId == f.DimensionSetId) && (f.AccountId == null || p.AccountId == f.AccountId)
            && (f.Kind != "earnings" || a.Type == AccountType.Revenue || a.Type == AccountType.Expense)
        select new Movement { Journal=j, Posting=p, Account=a };
    public Task<TrialBalance> TrialBalance(FinancialReportFilter filter, CancellationToken ct = default) => Read(filter, async (db,f,context) =>
    {
        var accounts = await db.Accounts.AsNoTracking().Where(a=>a.ChartOfAccountsId==context.ChartOfAccountsId).OrderBy(a=>a.Number).ToListAsync(ct);
        var totals = await Rows(db,f).GroupBy(m=>m.Posting.AccountId).Select(g=>new { Id=g.Key, Debit=g.Sum(m=>m.Posting.Debit), Credit=g.Sum(m=>m.Posting.Credit) }).ToDictionaryAsync(g=>g.Id,ct);
        var result = new List<AccountBalance>();
        foreach(var a in accounts)
        {
            await Require("ReadAccount",a.Id,ct); totals.TryGetValue(a.Id,out var total); var debit=total?.Debit??0; var credit=total?.Credit??0;
            result.Add(new(a.Id,a.Number,a.Name,a.Type,debit,credit,debit-credit,Math.Max(debit-credit,0),Math.Max(credit-debit,0)));
        }
        return new TrialBalance(f.To,result,result.Sum(a=>a.DebitBalance),result.Sum(a=>a.CreditBalance));
    },ct);
    public Task<IncomeStatement> IncomeStatement(FinancialReportFilter filter, CancellationToken ct = default) => Read(filter, async (db,f,context) =>
    {
        var accounts = await Statement(db,f with { Kind="earnings" }, f.From, ct);
        var revenue=accounts.Where(x=>x.Type==AccountType.Revenue).Sum(x=>x.Amount);
        var expenses=accounts.Where(x=>x.Type==AccountType.Expense).Sum(x=>x.Amount);
        return new IncomeStatement(context,f.From,f.To,f.DimensionSetId,accounts,revenue,expenses,revenue-expenses);
    },ct);
    public Task<BalanceSheet> BalanceSheet(FinancialReportFilter filter, CancellationToken ct = default) => Read(filter, async (db,f,context) =>
    {
        var all = await Statement(db,f with { From=DateOnly.MinValue, Kind="all" },DateOnly.MinValue,ct);
        var yearStart = new DateOnly(f.To.Year,1,1);
        var current = await Statement(db,f with { Kind="earnings" },yearStart,ct);
        // All posted closing effects already reduce P&L and/or increase retained equity; never add them twice.
        decimal Earnings(IEnumerable<StatementAccount> rows) => rows.Where(x=>x.Type==AccountType.Revenue).Sum(x=>x.Amount)-rows.Where(x=>x.Type==AccountType.Expense).Sum(x=>x.Amount);
        var total=Earnings(all); var currentEarnings=Earnings(current);
        var accounts=all.Where(x=>x.Type is AccountType.Asset or AccountType.Liability or AccountType.Equity).ToArray();
        return new BalanceSheet(context,f.To,f.DimensionSetId,accounts,accounts.Where(x=>x.Type==AccountType.Asset).Sum(x=>x.Amount),
            accounts.Where(x=>x.Type==AccountType.Liability).Sum(x=>x.Amount),accounts.Where(x=>x.Type==AccountType.Equity).Sum(x=>x.Amount),currentEarnings,total-currentEarnings);
    },ct);
    public Task<GeneralLedgerDetail> GeneralLedger(FinancialReportFilter filter,CancellationToken ct=default) => Read(filter,async(db,f,context)=>
    {
        var rows=await Detail(db,f,ct); return new GeneralLedgerDetail(context,f,rows.Take(f.Limit).ToArray(),rows.Count>f.Limit);
    },ct);
    public Task<AccountActivity> AccountActivity(FinancialReportFilter filter,CancellationToken ct=default) => Read(filter,async(db,f,context)=>
    {
        if(f.AccountId is null) throw new ArgumentException("Choose an account identity.");
        var account=await db.Accounts.AsNoTracking().SingleOrDefaultAsync(a=>a.Id==f.AccountId && a.ChartOfAccountsId==context.ChartOfAccountsId,ct)
            ?? throw new KeyNotFoundException("Account was not found."); await Require("ReadAccount",account.Id,ct);
        var query=Rows(db,f); var opening=await query.Where(m=>m.Journal.AccountingDate<f.From).SumAsync(m=>m.Posting.Debit-m.Posting.Credit,ct);
        var debit=await query.Where(m=>m.Journal.AccountingDate>=f.From).SumAsync(m=>m.Posting.Debit,ct);
        var credit=await query.Where(m=>m.Journal.AccountingDate>=f.From).SumAsync(m=>m.Posting.Credit,ct); var rows=await Detail(db,f,ct);
        return new AccountActivity(context,f,account,opening,debit,credit,opening+debit-credit,rows.Take(f.Limit).ToArray(),rows.Count>f.Limit);
    },ct);
    private async Task<List<StatementAccount>> Statement(GlDbContext db,FinancialReportFilter f,DateOnly from,CancellationToken ct)
    {
        var rows=await Rows(db,f).Where(m=>m.Journal.AccountingDate>=from).GroupBy(m=>new { m.Account.Id,m.Account.Number,m.Account.Name,m.Account.Type })
            .OrderBy(g=>g.Key.Number).Select(g=>new StatementAccount(g.Key.Id,g.Key.Number,g.Key.Name,g.Key.Type,
                g.Key.Type==AccountType.Liability || g.Key.Type==AccountType.Equity || g.Key.Type==AccountType.Revenue ? g.Sum(m=>m.Posting.Credit-m.Posting.Debit) : g.Sum(m=>m.Posting.Debit-m.Posting.Credit)))
            .ToListAsync(ct);
        foreach(var row in rows) await Require("ReadAccount",row.AccountId,ct); return rows;
    }
    private async Task<List<FinancialPostingLine>> Detail(GlDbContext db,FinancialReportFilter f,CancellationToken ct)
    {
        var rows=await Rows(db,f).Where(m=>m.Journal.AccountingDate>=f.From).OrderBy(m=>m.Journal.AccountingDate).ThenBy(m=>m.Journal.Id).ThenBy(m=>m.Posting.LineNumber)
            .Skip(f.Offset).Take(f.Limit+1).Select(m=>new FinancialPostingLine(m.Journal.Id,m.Posting.LineNumber,m.Account.Id,m.Account.Number,m.Account.Name,m.Account.Type,
                m.Journal.AccountingDate,m.Journal.Description,m.Posting.DimensionSetId!.Value,m.Journal.SourceModule,m.Journal.SourceDocumentId,m.Posting.Debit,m.Posting.Credit)).ToListAsync(ct);
        foreach(var id in rows.Select(x=>x.JournalId).Distinct()) await Require("ReadJournal",id,ct);
        foreach(var id in rows.Select(x=>x.AccountId).Distinct()) await Require("ReadAccount",id,ct); return rows;
    }
    private async Task<T> Read<T>(FinancialReportFilter filter,Func<GlDbContext,FinancialReportFilter,FinancialContext,Task<T>> read,CancellationToken ct)
    {
        if(filter.From>filter.To || filter.Limit is <1 or >200 || filter.Offset<0 || filter.Kind is not ("all" or "earnings")) throw new ArgumentException("Use an inclusive date range, limit 1–200, nonnegative offset and all/earnings filter.");
        await Require("ReadFinancialReports",filter.LedgerId,ct);
        await using var connection=await source.OpenConnectionAsync(ct); await using var tx=await connection.BeginTransactionAsync(IsolationLevel.RepeatableRead,ct);
        await using var db=new GlDbContext(new DbContextOptionsBuilder<GlDbContext>().UseNpgsql(connection).Options); await db.Database.UseTransactionAsync(tx,ct);
        var ledger=await FinancialContextResolver.Ledger(db,filter.LedgerId==Guid.Empty?null:filter.LedgerId,ct);
        await Require("ReadLedger",ledger.Id,ct); await Require("ReadLegalEntity",ledger.LegalEntityId,ct);
        if(filter.DimensionSetId is {} set)
        { await Require("ReadDimensions",set,ct); if(!await db.DimensionSets.AnyAsync(x=>x.Id==set && x.LedgerId==ledger.Id,ct)) throw new KeyNotFoundException("Dimension set was not found in this ledger."); }
        var context=new FinancialContext(ledger.LegalEntityId,ledger.Id,ledger.ChartOfAccountsId,ledger.FiscalCalendarId,ledger.FunctionalCurrency);
        var result=await read(db,filter with { LedgerId=ledger.Id },context); await tx.CommitAsync(ct); return result;
    }
    private async Task Require(string operation,Guid id,CancellationToken ct)
    { if(!await authorizer.IsAllowed(operation,id,ct)) throw new UnauthorizedAccessException("Financial report access denied."); }
}
