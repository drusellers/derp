using System.Data;
using DERP.Abstractions;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DERP.GL.Tests;

[NonParallelizable]
public sealed class AccountingPeriodTests
{
    private string connectionString = null!;
    private NpgsqlDataSource source = null!;
    private GlPeriodOperations periods = null!;
    private Guid cash;
    private Guid equity;
    private sealed class Actor(string name = "accountant") : ICurrentActor { public string ActorId => name; }
    private sealed class Access(string? denied = null) : IOperationAuthorizer
    { public Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken cancellationToken = default) => Task.FromResult(operation != denied); }
    private GlPeriodOperations Service(string? denied = null, string actor = "accountant") => new(source, TimeProvider.System, new Actor(actor), new Access(denied));
    private GlDbContext Db(bool retry = false) => new(new DbContextOptionsBuilder<GlDbContext>()
        .UseNpgsql(connectionString, pg => { if (retry) pg.EnableRetryOnFailure(); }).Options);

    [SetUp]
    public async Task Setup()
    {
        var settings = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("DERP_GL_TEST_POSTGRES_CONNECTION_STRING")
            ?? "Host=localhost;Port=54329;Username=derp;Password=derp")
            { Database = "derp_period_test_" + Guid.NewGuid().ToString("N"), ApplicationName = "period-tests-" + Guid.NewGuid().ToString("N") };
        connectionString = settings.ConnectionString;
        source = NpgsqlDataSource.Create(connectionString);
        periods = Service();
        await using var db = Db();
        await db.Database.EnsureCreatedAsync();
        await DERP.Testing.AccountingPeriodTestSetup.CreateBooks(source);
        var a = new Account("1000", "Cash", AccountType.Asset);
        var b = new Account("3000", "Equity", AccountType.Equity);
        db.AddRange(a, b); await db.SaveChangesAsync();
        cash = a.Id; equity = b.Id;
    }

    [TearDown]
    public async Task Cleanup()
    {
        if (source is not null) await source.DisposeAsync();
        if (connectionString is not null) { await using var db = Db(); await db.Database.EnsureDeletedAsync(); }
    }

    private JournalEntry Journal(DateOnly? date = null, bool post = true)
    {
        var j = new JournalEntry(date ?? new DateOnly(2026, 1, 15), "Period test");
        j.AddPosting(cash, 10, 0); j.AddPosting(equity, 0, 10);
        if (post) j.Post(DateTimeOffset.UtcNow, "accountant");
        return j;
    }

    [TestCase(1, 28)]
    [TestCase(2026, 28)]
    [TestCase(2028, 29)]
    [TestCase(9999, 28)]
    public async Task Year_has_twelve_exact_months_and_a_replayable_creation_receipt(int year, int februaryDays)
    {
        var command = Guid.NewGuid();
        var receipt = await periods.CreateYear(command, year);
        var rows = await periods.List(year);
        Assert.That(rows.Count, Is.EqualTo(12));
        Assert.That(rows.Select(p => p.Month), Is.EqualTo(Enumerable.Range(1, 12)));
        Assert.That(rows.All(p => p.Status == AccountingPeriodStatus.Future), Is.True);
        Assert.That(rows[1].EndDate.Day, Is.EqualTo(februaryDays));
        Assert.That(rows[0].StartDate, Is.EqualTo(new DateOnly(year, 1, 1)));
        Assert.That(rows[11].EndDate, Is.EqualTo(new DateOnly(year, 12, 31)));
        Assert.That((await periods.CreateYear(command, year)).Id, Is.EqualTo(receipt.Id));
        Assert.That((await periods.History(year)).Count, Is.EqualTo(1));
        Assert.That(receipt.Evaluation.GraphId, Is.EqualTo("CreateYear"));
        Assert.That(receipt.Evaluation.DefinitionVersion, Is.EqualTo(2));
        Assert.ThrowsAsync<InvalidOperationException>(() => Service(actor: "other").CreateYear(command, year));
        Assert.ThrowsAsync<OperationBlockedException>(() => periods.CreateYear(Guid.NewGuid(), year));
    }

    [TestCase(0)]
    [TestCase(10000)]
    public void Invalid_years_fail_before_database_access(int year) =>
        Assert.Throws<ArgumentException>(() => periods.CreateYear(Guid.NewGuid(), year));

    [Test]
    public async Task Missing_year_blocks_posting_but_not_drafts_and_preview_explains_recovery()
    {
        await using var db = Db();
        var draft = Journal(post: false); db.Add(draft); await db.SaveChangesAsync();
        var validation = await new GlJournalOperations(db).ValidateAsync(draft.Id);
        Assert.That(validation.CanPost, Is.False);
        Assert.That(validation.Errors.Single(), Does.Contain("create-year --year 2026"));
        draft.Post(DateTimeOffset.UtcNow, "accountant");
        Assert.ThrowsAsync<InvalidOperationException>(async () => await db.SaveChangesAsync());
        await using var fresh = Db();
        Assert.That((await fresh.JournalEntries.SingleAsync()).Status, Is.EqualTo(JournalEntryStatus.Draft));
        Assert.That(await fresh.AccountingPeriods.CountAsync(), Is.Zero);
    }

    [Test]
    public async Task Close_reopen_preserves_balances_warns_about_drafts_and_enforces_history_and_versions()
    {
        await CreateOpenYear();
        Guid draftId;
        await using (var db = Db(true))
        {
            var draft = Journal(post: false); draftId = draft.Id;
            db.AddRange(Journal(), draft); await db.SaveChangesAsync();
        }
        var jan = (await periods.List(2026))[0];
        await using var reportsDb = Db();
        var before = await new GlReports(reportsDb).TrialBalanceAsync(jan.EndDate);
        var ledgerBefore = await new GlReports(reportsDb).LedgerAsync("1000", jan.StartDate, jan.EndDate);
        var command = Guid.NewGuid();
        var closed = await periods.Close(command, jan.Id, jan.Version, "Month reviewed");
        Assert.That((await periods.Close(command, jan.Id, jan.Version, "Month reviewed")).Id, Is.EqualTo(command));
        Assert.ThrowsAsync<InvalidOperationException>(() => periods.Close(command, jan.Id, jan.Version, "Different reason"));
        Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => periods.Reopen(Guid.NewGuid(), jan.Id, jan.Version, "Stale"));
        var detail = await periods.Detail(jan.Id);
        Assert.That(closed.ResultingVersion, Is.EqualTo(detail.Period.Version));
        Assert.That(detail.DraftCount, Is.EqualTo(1));
        Assert.That(detail.Drafts.Single().Id, Is.EqualTo(draftId));
        Assert.That(detail.History[0].Reason, Is.EqualTo("Month reviewed"));
        Assert.That(detail.History[0].Before, Is.EqualTo(AccountingPeriodStatus.Open));
        Assert.That(detail.History[0].After, Is.EqualTo(AccountingPeriodStatus.Closed));
        Assert.ThrowsAsync<OperationBlockedException>(() => periods.Close(Guid.NewGuid(), jan.Id, detail.Period.Version, "Already closed"));
        await using (var blocked = Db())
        {
            blocked.Add(Journal());
            Assert.ThrowsAsync<InvalidOperationException>(async () => await blocked.SaveChangesAsync());
        }
        await using (var drafts = Db()) { drafts.Add(Journal(post: false)); await drafts.SaveChangesAsync(); }
        var reopened = await periods.Reopen(Guid.NewGuid(), jan.Id, detail.Period.Version, "Late correction");
        Assert.That(reopened.ResultingVersion, Is.Not.EqualTo(closed.ResultingVersion));
        Assert.That(reopened.ResultingVersion, Is.EqualTo((await periods.Detail(jan.Id)).Period.Version));
        var after = await new GlReports(reportsDb).TrialBalanceAsync(jan.EndDate);
        var ledgerAfter = await new GlReports(reportsDb).LedgerAsync("1000", jan.StartDate, jan.EndDate);
        Assert.That(after.Accounts, Is.EqualTo(before.Accounts));
        Assert.That(ledgerAfter, Is.EqualTo(ledgerBefore).Using<AccountLedger>((a, b) => a.ClosingBalance == b.ClosingBalance && a.OpeningBalance == b.OpeningBalance));
        await using var sync = Db();
        var savedDraft = await sync.JournalEntries.Include(j => j.Postings).SingleAsync(j => j.Id == draftId);
        savedDraft.Post(DateTimeOffset.UtcNow, "accountant");
        sync.SaveChanges();
        Assert.That((await periods.History(2026)).Count(o => o.Operation != "OpenPeriod"), Is.EqualTo(3));
    }

    [Test]
    public async Task Authorization_preview_and_reason_validation_are_shared_and_side_effect_free()
    {
        await CreateOpenYear();
        var jan = (await periods.List(2026))[0];
        var preview = await periods.Preview(jan.Id, "ClosePeriod");
        Assert.That(preview.Evaluation.Outcome, Is.EqualTo("closed"));
        Assert.That(GlPeriodDecisions.Graph("ClosePeriod").ToMermaid(), Does.Contain("state -->|Yes| closed"));
        Assert.That((await Service("ClosePeriod").Preview(jan.Id, "ClosePeriod")).Evaluation.Outcome, Is.EqualTo("denied"));
        Assert.ThrowsAsync<UnauthorizedAccessException>(() => Service("ClosePeriod").Close(Guid.NewGuid(), jan.Id, jan.Version, "Denied"));
        Assert.ThrowsAsync<UnauthorizedAccessException>(() => Service("ReadAccountingPeriods").Detail(jan.Id));
        Assert.Throws<ArgumentException>(() => periods.Close(Guid.NewGuid(), jan.Id, jan.Version, " "));
        Assert.Throws<ArgumentException>(() => periods.Close(Guid.NewGuid(), jan.Id, jan.Version, "two\nlines"));
        Assert.Throws<ArgumentException>(() => periods.Close(Guid.NewGuid(), jan.Id, jan.Version, new string('x', 501)));
        Assert.That((await periods.History(2026)).Count(o => o.Operation != "OpenPeriod"), Is.EqualTo(1));
    }

    [Test]
    public async Task Direct_tracked_calendar_changes_and_forged_or_mutated_history_are_rejected()
    {
        await periods.CreateYear(Guid.NewGuid(), 2026);
        await using var db = Db();
        var period = await db.AccountingPeriods.FirstAsync();
        db.Entry(period).Property(p => p.Status).CurrentValue = AccountingPeriodStatus.Closed;
        Assert.ThrowsAsync<InvalidOperationException>(async () => await db.SaveChangesAsync());
        db.ChangeTracker.Clear();
        period = await db.AccountingPeriods.FirstAsync(); db.Remove(period);
        Assert.ThrowsAsync<InvalidOperationException>(async () => await db.SaveChangesAsync());
        db.ChangeTracker.Clear();
        var history = await db.PeriodOperations.SingleAsync(); history.CreatedBy = "tamper";
        Assert.ThrowsAsync<InvalidOperationException>(async () => await db.SaveChangesAsync());
        db.ChangeTracker.Clear(); db.Remove(await db.PeriodOperations.SingleAsync());
        Assert.ThrowsAsync<InvalidOperationException>(async () => await db.SaveChangesAsync());
        db.ChangeTracker.Clear();
        var forged = (PeriodOperation)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(PeriodOperation));
        forged.Id = Guid.NewGuid(); db.Add(forged);
        Assert.ThrowsAsync<InvalidOperationException>(async () => await db.SaveChangesAsync());
    }

    [Test]
    public async Task Concurrent_year_setup_is_atomic_and_identical_commands_replay()
    {
        var id = Guid.NewGuid();
        var results = await Task.WhenAll(periods.CreateYear(id, 2026), periods.CreateYear(id, 2026));
        Assert.That(results.Select(r => r.Id), Is.All.EqualTo(id));
        Assert.That((await periods.List(2026)).Count, Is.EqualTo(12));
        Assert.That((await periods.History(2026)).Count, Is.EqualTo(1));
    }

    [TestCase(IsolationLevel.ReadCommitted)]
    [TestCase(IsolationLevel.Serializable)]
    public async Task Posting_holds_period_lock_until_caller_commits_and_close_waits(IsolationLevel isolation)
    {
        await CreateOpenYear();
        var jan = (await periods.List(2026))[0];
        await using var db = Db();
        await using var transaction = await db.Database.BeginTransactionAsync(isolation);
        db.Add(Journal()); await db.SaveChangesAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var close = periods.Close(Guid.NewGuid(), jan.Id, jan.Version, "After posting", timeout.Token);
        await WaitForLock(timeout.Token);
        Assert.That(close.IsCompleted, Is.False);
        await transaction.CommitAsync();
        await close;
        Assert.That((await periods.List(2026))[0].Status, Is.EqualTo(AccountingPeriodStatus.Closed));
        await using var inspect = Db(); Assert.That(await inspect.JournalEntries.CountAsync(), Is.EqualTo(1));
    }

    [TestCase(IsolationLevel.ReadCommitted)]
    [TestCase(IsolationLevel.Serializable)]
    public async Task Posting_waits_for_close_and_cannot_commit_in_closed_month(IsolationLevel isolation)
    {
        await CreateOpenYear();
        await using var locker = await source.OpenConnectionAsync();
        await using var transaction = await locker.BeginTransactionAsync();
        // Hold the same row update performed by ClosePeriod until the test releases commit.
        await using (var command = new NpgsqlCommand("UPDATE gl.accounting_periods SET status = 'Closed' WHERE year = 2026 AND month = 1", locker, transaction))
            await command.ExecuteNonQueryAsync();
        await using var db = Db();
        await using var postingTransaction = await db.Database.BeginTransactionAsync(isolation);
        db.Add(Journal());
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var posting = db.SaveChangesAsync(timeout.Token);
        await WaitForLock(timeout.Token);
        await transaction.CommitAsync();
        try { await posting; Assert.Fail("Posting must reject or serialize-fail after close."); }
        catch (Exception ex) when (ex is InvalidOperationException || ex is PostgresException { SqlState: "40001" }) { }
        await postingTransaction.RollbackAsync();
        await using var fresh = Db(); fresh.Add(Journal());
        Assert.ThrowsAsync<InvalidOperationException>(async () => await fresh.SaveChangesAsync());
        await using var inspect = Db(); Assert.That(await inspect.JournalEntries.CountAsync(), Is.Zero);
    }

    [Test]
    public async Task Multi_month_save_is_atomic_and_caller_rollback_releases_locks_and_changes()
    {
        await CreateOpenYear();
        var jan = (await periods.List(2026))[0];
        await periods.Close(Guid.NewGuid(), jan.Id, jan.Version, "January reviewed");
        await using (var db = Db())
        {
            db.AddRange(Journal(new(2026, 2, 1)), Journal(new(2026, 1, 31)));
            Assert.ThrowsAsync<InvalidOperationException>(async () => await db.SaveChangesAsync());
        }
        await using (var db = Db())
        {
            await using var transaction = await db.Database.BeginTransactionAsync();
            db.Add(Journal(new(2026, 2, 28))); await db.SaveChangesAsync();
            await transaction.RollbackAsync();
        }
        await using var inspect = Db(); Assert.That(await inspect.JournalEntries.CountAsync(), Is.Zero);
        var feb = (await periods.List(2026))[1];
        await periods.Close(Guid.NewGuid(), feb.Id, feb.Version, "Rollback released lock");
    }

    [Test]
    public async Task Failed_history_insert_rolls_back_year_creation_and_period_transition()
    {
        await using var db = Db();
        await db.Database.ExecuteSqlRawAsync("""
            CREATE FUNCTION gl.fail_period_history() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN RAISE EXCEPTION 'test history failure'; END; $$;
            CREATE TRIGGER fail_history BEFORE INSERT ON gl.period_operations
                FOR EACH ROW EXECUTE FUNCTION gl.fail_period_history();
            """);
        Assert.ThrowsAsync<DbUpdateException>(() => periods.CreateYear(Guid.NewGuid(), 2026));
        Assert.That(await db.AccountingPeriods.CountAsync(), Is.Zero);
        await db.Database.ExecuteSqlRawAsync("DROP TRIGGER fail_history ON gl.period_operations");
        await CreateOpenYear();
        var jan = (await periods.List(2026))[0];
        await db.Database.ExecuteSqlRawAsync("CREATE TRIGGER fail_history BEFORE INSERT ON gl.period_operations FOR EACH ROW EXECUTE FUNCTION gl.fail_period_history()");
        Assert.ThrowsAsync<DbUpdateException>(() => periods.Close(Guid.NewGuid(), jan.Id, jan.Version, "Must roll back"));
        var actual = (await periods.List(2026))[0];
        Assert.That(actual.Status, Is.EqualTo(AccountingPeriodStatus.Open));
        Assert.That(actual.Version, Is.EqualTo(jan.Version));
        Assert.That((await periods.History(2026)).Count(o => o.Operation != "OpenPeriod"), Is.EqualTo(1));
    }

    private async Task CreateOpenYear()
    {
        await periods.CreateYear(Guid.NewGuid(), 2026);
        foreach (var period in await periods.List(2026))
            await periods.Open(Guid.NewGuid(), period.Id, period.Version, "Explicit test opening");
    }

    private async Task WaitForLock(CancellationToken ct)
    {
        await using var connection = await source.OpenConnectionAsync(ct);
        while (true)
        {
            await using var command = new NpgsqlCommand("SELECT count(*) FROM pg_stat_activity WHERE datname = current_database() AND wait_event_type = 'Lock' AND query LIKE '%accounting_periods%'", connection);
            if (Convert.ToInt32(await command.ExecuteScalarAsync(ct)) > 0) return;
            await Task.Delay(20, ct);
        }
    }
}
