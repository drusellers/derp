using System.Data;
using DERP.GL;
using Microsoft.EntityFrameworkCore;
using Npgsql;
namespace DERP.Accounting.Tests;
public sealed partial class GovernedJournalTests
{
    private FinancialReports Reports(string? denied=null)=>new(source,new Access(denied));
    private BalanceOperations Balances(string? denied=null,string actor="controller")=>new(source,new Access(denied),new Actor(actor),new Clock());
    private async Task<JournalEntry> Entry(DateOnly date,params JournalDraftLine[] lines)
    {
        await using var db=Db(); var commands=Service(db);
        var draft=await commands.Create(new(Guid.NewGuid(),date,"Independent bookkeeping",Lines:lines));
        return await commands.Post(new(draft.Id,draft.Version,Guid.NewGuid()));
    }
    [Test]
    public async Task Independent_statements_reconcile_projection_and_separate_current_prior_and_closed_earnings()
    {
        await using(var db=Db()) { db.AddRange(new Account("4000","Sales",AccountType.Revenue),new Account("5000","Expenses",AccountType.Expense)); await db.SaveChangesAsync(); }
        await DERP.Testing.AccountingPeriodTestSetup.CreateYear(connection,2025);
        await Entry(new(2025,12,31),new("1000",50,0),new("4000",0,50));
        await Posted();
        await Entry(Date,new("1000",100,0),new("4000",0,100));
        await Entry(Date,new("5000",30,0),new("1000",0,30));
        await using var inspect=Db(); var ledger=(await inspect.Ledgers.SingleAsync()).Id;
        var filter=new FinancialReportFilter(ledger,new(2026,1,1),new(2026,12,31));
        var income=await Reports().IncomeStatement(filter); Assert.That(income.NetIncome,Is.EqualTo(70));
        var balance=await Reports().BalanceSheet(filter);
        Assert.That(balance.Assets,Is.EqualTo(220)); Assert.That(balance.Equity,Is.EqualTo(100));
        Assert.That(balance.CurrentYearEarnings,Is.EqualTo(70)); Assert.That(balance.UnclosedPriorYearEarnings,Is.EqualTo(50)); Assert.That(balance.Difference,Is.Zero);
        var activity=await Reports().AccountActivity(filter with { AccountId=cash,Limit=1 });
        Assert.That(activity.OpeningBalance,Is.EqualTo(50)); Assert.That(activity.ClosingBalance,Is.EqualTo(220)); Assert.That(activity.HasMore,Is.True);
        var first=await Reports().GeneralLedger(filter with { Limit=1 }); var second=await Reports().GeneralLedger(filter with { Limit=1,Offset=1 });
        Assert.That(first.Lines.Single(),Is.Not.EqualTo(second.Lines.Single()));
        Assert.That((await Balances().Reconcile(ledger)).Matches,Is.True);
        var rebuild=new RebuildLedgerBalances(Guid.NewGuid(),ledger,"Verify independent books");
        Assert.That((await Balances().Rebuild(rebuild)).Matches,Is.True); Assert.That((await Balances().Rebuild(rebuild)).Matches,Is.True);
        Assert.ThrowsAsync<InvalidOperationException>(()=>Balances(actor:"other").Rebuild(rebuild));
        Assert.ThrowsAsync<UnauthorizedAccessException>(()=>Reports("ReadJournal").GeneralLedger(filter));
        Assert.ThrowsAsync<UnauthorizedAccessException>(()=>Reports("ReadFinancialReports").BalanceSheet(filter));
        await Entry(Date,new("4000",100,0),new("5000",0,30),new("3000",0,70));
        var closed=await Reports().BalanceSheet(filter); Assert.That(closed.CurrentYearEarnings,Is.Zero); Assert.That(closed.Equity,Is.EqualTo(170)); Assert.That(closed.Difference,Is.Zero);
        Assert.That((await Balances().Reconcile(ledger)).Matches,Is.True);
    }
    [Test]
    public async Task Projection_or_rebuild_failure_rolls_back_cache_journal_receipt_and_event_effects()
    {
        await Posted(); await using var db=Db(); var ledger=(await db.Ledgers.SingleAsync()).Id;
        var before=await db.LedgerAccountBalances.AsNoTracking().Select(x=>new { x.AccountId,x.Debit,x.Credit }).OrderBy(x=>x.AccountId).ToListAsync();
        await Execute("CREATE FUNCTION gl.fail_cache() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'cache failure'; END $$; CREATE TRIGGER fail_cache BEFORE INSERT ON gl.ledger_account_balances FOR EACH ROW EXECUTE FUNCTION gl.fail_cache()");
        Assert.ThrowsAsync<PostgresException>(()=>Balances().Rebuild(new(Guid.NewGuid(),ledger,"Injected rebuild failure")));
        var draft=await Draft();
        Assert.ThrowsAsync<PostgresException>(()=>Service(db).Post(new(draft.Id,draft.Version,Guid.NewGuid())));
        var after=await db.LedgerAccountBalances.AsNoTracking().Select(x=>new { x.AccountId,x.Debit,x.Credit }).OrderBy(x=>x.AccountId).ToListAsync();
        Assert.That(after,Is.EqualTo(before)); Assert.That((await Service(db).Detail(draft.Id)).Journal.Status,Is.EqualTo(JournalEntryStatus.Draft));
        await using var events=Events(); Assert.That(await events.Events.CountAsync(),Is.EqualTo(1));
    }
    [TestCase(IsolationLevel.ReadCommitted)]
    [TestCase(IsolationLevel.Serializable)]
    public async Task Rebuild_waits_for_shared_posting_and_includes_its_committed_effect(IsolationLevel isolation)
    {
        var draft=await Draft(); await using var db=Db(); var ledger=(await db.Ledgers.SingleAsync()).Id;
        await using var tx=await db.Database.BeginTransactionAsync(isolation);
        await Service(db).Post(new(draft.Id,draft.Version,Guid.NewGuid()));
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var rebuild=Balances().Rebuild(new(Guid.NewGuid(),ledger,"After concurrent posting"),timeout.Token);
        await WaitForBalanceLock(timeout.Token); await tx.CommitAsync(timeout.Token);
        Assert.That((await rebuild).Matches,Is.True);
    }
    [Test]
    public async Task Posting_waits_for_rebuild_barrier_and_reconciles_after_release()
    {
        var draft=await Draft(); await using var db=Db(); var ledger=(await db.Ledgers.SingleAsync()).Id;
        await using var c=await source.OpenConnectionAsync(); await using var tx=await c.BeginTransactionAsync();
        await using(var cmd=new NpgsqlCommand("SELECT pg_advisory_xact_lock(hashtextextended(@ledger::text,7355))",c,tx))
        { cmd.Parameters.AddWithValue("ledger",ledger); await cmd.ExecuteNonQueryAsync(); }
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var post=Service(db).Post(new(draft.Id,draft.Version,Guid.NewGuid()),timeout.Token);
        await WaitForBalanceLock(timeout.Token); await tx.CommitAsync(timeout.Token); await post;
        Assert.That((await Balances().Reconcile(ledger)).Matches,Is.True);
    }
    private async Task WaitForBalanceLock(CancellationToken ct)
    {
        await using var observer=await source.OpenConnectionAsync(ct);
        while(true)
        {
            await using var cmd=new NpgsqlCommand("SELECT EXISTS(SELECT 1 FROM pg_stat_activity WHERE datname=current_database() AND wait_event_type='Lock' AND query LIKE '%7355%')",observer);
            if((bool)(await cmd.ExecuteScalarAsync(ct))!) return; await Task.Delay(20,ct);
        }
    }
}
