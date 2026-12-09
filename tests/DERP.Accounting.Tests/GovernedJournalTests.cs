using System.Data;
using System.Data.Common;
using DERP.Abstractions;
using DERP.Abstractions.Events;
using DERP.ApplicationComposition;
using DERP.EventManagement;
using DERP.GL;
using DERP.Migrations;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DERP.Accounting.Tests;

[NonParallelizable]
public sealed partial class GovernedJournalTests
{
    private string connection = null!;
    private NpgsqlDataSource source = null!;
    private DbContext[] contexts = [];
    private Guid cash;
    private Guid equity;
    private static readonly DateOnly Date = new(2026, 1, 15);
    private sealed class Actor(string id = "controller") : ICurrentActor { public string ActorId => id; }
    private sealed class Access(string? denied = null) : IOperationAuthorizer
    { public Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken cancellationToken = default) => Task.FromResult(operation != denied); }
    private sealed class Clock : TimeProvider { public override DateTimeOffset GetUtcNow() => new(2026, 1, 20, 12, 0, 0, TimeSpan.Zero); }
    private GlDbContext Db() => new(new DbContextOptionsBuilder<GlDbContext>().UseNpgsql(connection).Options);
    private JournalMaintenance Service(GlDbContext db, string? denied = null, string actor = "controller", IEventPublisherFactory? publishers = null) =>
        new(db, new Access(denied), new Actor(actor), new Clock(), publishers ?? EventPublisherComposition.Create(new Actor(actor)));
    private EventDbContext Events() => new(ModuleContexts.Options<EventDbContext>("events", connection));
    private async Task Execute(string sql)
    {
        await using var c = await source.OpenConnectionAsync();
        await using var command = new NpgsqlCommand(sql, c); await command.ExecuteNonQueryAsync();
    }

    [SetUp]
    public async Task Setup()
    {
        var settings = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("DERP_MIGRATIONS_TEST_POSTGRES_CONNECTION_STRING")
            ?? ModuleContexts.DesignTimeConnection) { Database = "derp_governed_journal_" + Guid.NewGuid().ToString("N") };
        connection = settings.ConnectionString; source = NpgsqlDataSource.Create(connection);
        contexts = ModuleContexts.CreateAll(connection);
        foreach (var db in contexts) await db.Database.MigrateAsync();
        await DERP.Testing.AccountingPeriodTestSetup.CreateYear(connection);
        await using var gl = Db();
        var a = new Account("1000", "Cash", AccountType.Asset); var b = new Account("3000", "Equity", AccountType.Equity);
        gl.AddRange(a, b); await gl.SaveChangesAsync(); cash = a.Id; equity = b.Id;
    }
    [TearDown]
    public async Task Cleanup()
    {
        await source.DisposeAsync(); foreach (var db in contexts) await db.DisposeAsync();
        await using var gl = Db(); await gl.Database.EnsureDeletedAsync();
    }
    private async Task<JournalEntry> Draft()
    {
        await using var db = Db();
        return await Service(db).Create(new(Guid.NewGuid(), Date, "Owner funding",
            Lines: [new("1000", 100, 0), new("3000", 0, 100)], OccurrenceDate: Date.AddDays(-2)));
    }
    private async Task<JournalEntry> Posted()
    {
        var draft = await Draft(); await using var db = Db();
        return await Service(db).Post(new(draft.Id, draft.Version, Guid.NewGuid()));
    }

    [Test]
    public async Task Validation_is_durable_but_edits_invalidate_it_and_posting_rechecks_current_rules()
    {
        var draft = await Draft(); await using var db = Db(); var commands = Service(db);
        var request = new ValidateJournal(Guid.NewGuid(), draft.Id, draft.Version);
        var validated = await commands.Validate(request);
        Assert.That(validated.ResultStatus, Is.EqualTo(JournalEntryStatus.Validated));
        Assert.That(validated.Evaluation.GraphId, Is.EqualTo("ValidateJournal")); Assert.That(validated.Evaluation.DefinitionVersion, Is.EqualTo(1));
        var appended = await commands.Append(new(draft.Id, validated.ResultingVersion, "1000", 5, 0, Guid.NewGuid()));
        Assert.That(appended.Status, Is.EqualTo(JournalEntryStatus.Draft)); Assert.That(appended.ValidatedAt, Is.Null);
        Assert.ThrowsAsync<InvalidOperationException>(() => commands.Post(new(draft.Id, appended.Version, Guid.NewGuid())));
        var balanced = await commands.Append(new(draft.Id, appended.Version, "3000", 0, 5, Guid.NewGuid()));
        var post = new PostJournal(draft.Id, balanced.Version, Guid.NewGuid());
        var posted = await commands.Post(post);
        Assert.That((await commands.Post(post)).Id, Is.EqualTo(posted.Id));
        Assert.That((await commands.Validate(request)).Id, Is.EqualTo(validated.Id), "Replay returns the immutable validation receipt, not a new validation.");
        Assert.That(posted.OccurrenceDate, Is.EqualTo(Date.AddDays(-2)));
        Assert.That(posted.AccountingDate, Is.EqualTo(Date)); Assert.That(posted.RecordedAt, Is.EqualTo(new Clock().GetUtcNow()));
        await using var events = Events(); Assert.That(await events.Events.CountAsync(), Is.EqualTo(1));
        Assert.That((await commands.History(draft.Id)).Count, Is.EqualTo(5));
    }

    [Test]
    public async Task Full_reversal_preserves_original_and_offsets_in_its_own_date_even_after_account_deactivation()
    {
        var original = await Posted(); await using var db = Db();
        foreach (var account in await db.Accounts.ToListAsync()) account.Deactivate();
        await db.SaveChangesAsync(); db.ChangeTracker.Clear();
        var request = new ReverseJournal(Guid.NewGuid(), original.Id, original.Version, Guid.NewGuid(), new(2026, 2, 1), "Correct funding");
        var receipt = await Service(db).Reverse(request);
        Assert.That((await Service(db).Reverse(request)).Id, Is.EqualTo(receipt.Id));
        var rows = await db.JournalEntries.AsNoTracking().Include(j => j.Postings).OrderBy(j => j.AccountingDate).ToListAsync();
        Assert.That(rows.Count, Is.EqualTo(2));
        Assert.That(rows[0].Status, Is.EqualTo(JournalEntryStatus.Posted)); Assert.That(rows[0].Version, Is.EqualTo(original.Version));
        Assert.That(rows[1].ReversesJournalId, Is.EqualTo(original.Id)); Assert.That(rows[1].SourceEffect, Is.EqualTo($"reversal:{original.Id:D}"));
        Assert.That(rows[1].Postings.OrderBy(p => p.LineNumber).Select(p => (p.AccountId, p.Debit, p.Credit)),
            Is.EqualTo(rows[0].Postings.OrderBy(p => p.LineNumber).Select(p => (p.AccountId, p.Credit, p.Debit))));
        Assert.That((await new GlReports(db).BalanceAsync("1000", new(2026, 1, 31))).SignedBalance, Is.EqualTo(100));
        Assert.That((await new GlReports(db).BalanceAsync("1000", new(2026, 2, 1))).SignedBalance, Is.Zero);
        await using var events = Events(); Assert.That(await events.Events.CountAsync(), Is.EqualTo(3));
        Assert.That(await events.Events.CountAsync(e => e.Type == JournalEvents.Reversed), Is.EqualTo(1));
        Assert.ThrowsAsync<InvalidOperationException>(() => Service(db).Reverse(new(Guid.NewGuid(), rows[1].Id, rows[1].Version, Guid.NewGuid(), Date, "No reversal chains")));
    }

    [Test]
    public async Task Concurrent_distinct_reversal_commands_cannot_reverse_the_same_original_twice()
    {
        var original = await Posted();
        async Task<bool> Attempt()
        {
            await using var db = Db();
            try { await Service(db).Reverse(new(Guid.NewGuid(), original.Id, original.Version, Guid.NewGuid(), Date, "Concurrent correction")); return true; }
            catch (InvalidOperationException) { return false; }
        }
        var results = await Task.WhenAll(Attempt(), Attempt()); Assert.That(results.Count(result => result), Is.EqualTo(1));
        await using var verify = Db(); Assert.That(await verify.JournalEntries.CountAsync(j => j.ReversesJournalId == original.Id), Is.EqualTo(1));
    }

    [Test]
    public async Task Cancellation_retains_a_draft_and_its_receipt_without_affecting_the_books()
    {
        var draft = await Draft(); await using var db = Db(); var commands = Service(db);
        var request = new CancelJournal(Guid.NewGuid(), draft.Id, draft.Version, "Prepared in error");
        var cancelled = await commands.Cancel(request); Assert.That((await commands.Cancel(request)).Id, Is.EqualTo(cancelled.Id));
        Assert.That(cancelled.ResultStatus, Is.EqualTo(JournalEntryStatus.Cancelled));
        Assert.ThrowsAsync<InvalidOperationException>(() => commands.Append(new(draft.Id, null, "1000", 1, 0, Guid.NewGuid())));
        Assert.That((await new GlReports(db).TrialBalanceAsync(Date)).TotalDebit, Is.Zero);
        await using var events = Events(); Assert.That(await events.Events.CountAsync(e => e.Type == JournalEvents.Cancelled), Is.EqualTo(1));
    }

    [Test]
    public async Task Replay_is_actor_bound_reauthorized_and_rejects_changed_content()
    {
        var draft = await Draft(); await using var db = Db();
        var request = new PostJournal(draft.Id, draft.Version, Guid.NewGuid()); await Service(db).Post(request);
        Assert.ThrowsAsync<InvalidOperationException>(() => Service(db, actor: "other").Post(request));
        Assert.ThrowsAsync<InvalidOperationException>(() => Service(db).Post(request with { ExpectedVersion = Guid.NewGuid() }));
        Assert.ThrowsAsync<UnauthorizedAccessException>(() => Service(db, denied: "PostToLedger").Post(request));
        Assert.ThrowsAsync<UnauthorizedAccessException>(() => Service(db, denied: "ReadLedger").Detail(draft.Id));
        Assert.ThrowsAsync<UnauthorizedAccessException>(() => Service(db, denied: "ReadLegalEntity").History(draft.Id));
    }

    [Test]
    public async Task Closed_period_and_source_ownership_block_manual_compensation_without_partial_effects()
    {
        var original = await Posted(); await using var db = Db();
        var periods = new GlPeriodOperations(source, new Clock(), new Actor(), new Access());
        var january = (await periods.List(2026))[0]; await periods.Close(Guid.NewGuid(), january.Id, january.Version, "Reviewed");
        Assert.ThrowsAsync<InvalidOperationException>(() => Service(db).Reverse(new(Guid.NewGuid(), original.Id, original.Version, Guid.NewGuid(), Date, "Closed month")));
        Assert.That(await db.JournalEntries.CountAsync(), Is.EqualTo(1));
        await using var other = Db(); await using var tx = await other.Database.BeginTransactionAsync();
        var sourceJournal = new JournalEntry(new(2026, 2, 1), "Vendor document", "payables.invoices", Guid.NewGuid().ToString());
        sourceJournal.AddPosting(cash, 10, 0); sourceJournal.AddPosting(equity, 0, 10);
        await new GlPosting(new Access(), new Actor(), new Clock(), EventPublisherComposition.Create(new Actor())).PostInTransaction(other, sourceJournal);
        await tx.CommitAsync();
        Assert.ThrowsAsync<ArgumentException>(() => Service(db).Reverse(new(Guid.NewGuid(), sourceJournal.Id, sourceJournal.Version, Guid.NewGuid(), new(2026, 2, 1), "Wrong boundary")));
    }

    [Test]
    public async Task Missing_platform_publication_composition_fails_closed_before_financial_effects()
    {
        var draft = await Draft(); await using var db = Db();
        var commands = new JournalMaintenance(db, new Access(), new Actor(), new Clock());
        Assert.ThrowsAsync<InvalidOperationException>(() => commands.Post(new(draft.Id, draft.Version, Guid.NewGuid())));
        Assert.That((await db.JournalEntries.AsNoTracking().SingleAsync()).Status, Is.EqualTo(JournalEntryStatus.Draft));
        Assert.That(await db.JournalOperations.CountAsync(), Is.EqualTo(1));
        await using var events = Events(); Assert.That(await events.Events.CountAsync(), Is.Zero);
    }

    private sealed class FailAfterPublication(IEventPublisherFactory real) : IEventPublisherFactory
    {
        public ITransactionalEventPublisher ForModule<TModule>() where TModule : DERP.Abstractions.Modules.IModule => new Failing(real.ForModule<TModule>());
        private sealed class Failing(ITransactionalEventPublisher real) : ITransactionalEventPublisher
        {
            public async Task<Guid> Publish<T>(DbTransaction transaction, string eventType, EventPublication<T> publication, CancellationToken ct = default)
            { await real.Publish(transaction, eventType, publication, ct); throw new InvalidOperationException("Injected after event insert"); }
        }
    }
    [Test]
    public async Task Publication_or_receipt_failure_rolls_back_status_event_and_command_history_together()
    {
        var draft = await Draft(); await using var db = Db();
        var request = new PostJournal(draft.Id, draft.Version, Guid.NewGuid());
        Assert.ThrowsAsync<InvalidOperationException>(() => Service(db, publishers: new FailAfterPublication(EventPublisherComposition.Create(new Actor()))).Post(request));
        await using var events = Events(); Assert.That(await events.Events.CountAsync(), Is.Zero);
        Assert.That((await db.JournalEntries.AsNoTracking().SingleAsync()).Status, Is.EqualTo(JournalEntryStatus.Draft));
        await Execute("""
            CREATE FUNCTION gl.fail_post_receipt() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN
                IF NEW.operation = 'Post' THEN RAISE EXCEPTION 'Injected receipt failure'; END IF; RETURN NEW; END $$;
            CREATE TRIGGER fail_post_receipt BEFORE INSERT ON gl.journal_operations FOR EACH ROW EXECUTE FUNCTION gl.fail_post_receipt();
            """);
        Assert.ThrowsAsync<DbUpdateException>(() => Service(db).Post(request));
        Assert.That(await events.Events.CountAsync(), Is.Zero);
        Assert.That(await db.JournalOperations.CountAsync(), Is.EqualTo(1));
        await Execute("DROP TRIGGER fail_post_receipt ON gl.journal_operations; DROP FUNCTION gl.fail_post_receipt();");
        await Service(db).Post(request); Assert.That(await events.Events.CountAsync(), Is.EqualTo(1));
    }

    [Test]
    public async Task A_caller_owned_transaction_rolls_back_journal_and_event_without_a_nested_commit()
    {
        await using var db = Db(); await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var journal = new JournalEntry(Date, "Transaction-owned"); journal.AddPosting(cash, 10, 0); journal.AddPosting(equity, 0, 10);
        await new GlPosting(new Access(), new Actor(), new Clock(), EventPublisherComposition.Create(new Actor())).PostInTransaction(db, journal);
        await tx.RollbackAsync();
        await using var check = Db(); await using var events = Events();
        Assert.That(await check.JournalEntries.CountAsync(), Is.Zero); Assert.That(await events.Events.CountAsync(), Is.Zero);
    }

    private async Task WaitForDatabaseLock(CancellationToken ct)
    {
        while (true)
        {
            await using var c = await source.OpenConnectionAsync(ct);
            await using var command = new NpgsqlCommand("SELECT EXISTS (SELECT 1 FROM pg_stat_activity WHERE datname = current_database() AND wait_event_type = 'Lock')", c);
            if (await command.ExecuteScalarAsync(ct) is true) return;
            await Task.Delay(20, ct); // Poll an observed database lock, never infer ordering from elapsed time.
        }
    }

    [Test]
    public async Task Posting_waits_for_account_deactivation_and_rechecks_the_locked_account()
    {
        var draft = await Draft();
        await using var c = await source.OpenConnectionAsync(); await using var tx = await c.BeginTransactionAsync();
        await using (var deactivate = new NpgsqlCommand("UPDATE gl.accounts SET is_active = false WHERE id = @id", c, tx))
        { deactivate.Parameters.AddWithValue("id", cash); await deactivate.ExecuteNonQueryAsync(); }
        await using var db = Db(); using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var posting = Service(db).Post(new(draft.Id, draft.Version, Guid.NewGuid()), timeout.Token);
        var committed = false;
        try
        {
            await WaitForDatabaseLock(timeout.Token); await tx.CommitAsync(timeout.Token); committed = true;
            Assert.ThrowsAsync<InvalidOperationException>(async () => await posting);
        }
        finally
        {
            if (!committed) await tx.RollbackAsync();
            try { await posting; } catch (InvalidOperationException) { } catch (OperationCanceledException) { }
        }
        await using var events = Events(); Assert.That(await events.Events.CountAsync(), Is.Zero);
        Assert.That((await db.JournalEntries.AsNoTracking().SingleAsync()).Status, Is.EqualTo(JournalEntryStatus.Draft));
    }

    [TestCase(IsolationLevel.ReadCommitted)]
    [TestCase(IsolationLevel.Serializable)]
    public async Task Posted_journal_holds_account_eligibility_through_the_callers_commit(IsolationLevel isolation)
    {
        await using var db = Db(); await using var tx = await db.Database.BeginTransactionAsync(isolation);
        var journal = new JournalEntry(Date, "Locked eligibility"); journal.AddPosting(cash, 10, 0); journal.AddPosting(equity, 0, 10);
        await new GlPosting(new Access(), new Actor(), new Clock(), EventPublisherComposition.Create(new Actor())).PostInTransaction(db, journal);
        await using var c = await source.OpenConnectionAsync();
        await using var deactivate = new NpgsqlCommand("UPDATE gl.accounts SET is_active = false WHERE id = @id", c);
        deactivate.Parameters.AddWithValue("id", cash);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var change = deactivate.ExecuteNonQueryAsync(timeout.Token);
        try { await WaitForDatabaseLock(timeout.Token); await tx.CommitAsync(timeout.Token); Assert.That(await change, Is.EqualTo(1)); }
        finally { if (db.Database.CurrentTransaction is not null) await tx.RollbackAsync(); }
        await using var verify = Db(); Assert.That(await verify.JournalEntries.CountAsync(j => j.Status == JournalEntryStatus.Posted), Is.EqualTo(1));
    }

    [Test]
    public async Task A_balanced_but_inexact_SQL_reversal_is_rejected_at_commit()
    {
        var original = await Posted(); await using var db = Db(); await using var tx = await db.Database.BeginTransactionAsync();
        var id = Guid.NewGuid();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO gl.journal_entries (id, ledger_id, chart_of_accounts_id, accounting_date, occurrence_date, description, source_effect, status,
                reverses_journal_id, validated_at, validated_by, posted_at, posted_by, created_at, created_by, version)
            SELECT {id}, ledger_id, chart_of_accounts_id, accounting_date, occurrence_date, 'Wrong reversal', {$"reversal:{original.Id:D}"}, 'Posted',
                {original.Id}, validated_at, validated_by, posted_at, posted_by, created_at, created_by, gen_random_uuid()
            FROM gl.journal_entries WHERE id = {original.Id};
            INSERT INTO gl.postings (id, journal_entry_id, chart_of_accounts_id, line_number, account_id, debit, credit, created_at, created_by, version)
            SELECT gen_random_uuid(), {id}, chart_of_accounts_id, line_number, account_id, credit / 2, debit / 2, created_at, created_by, gen_random_uuid()
            FROM gl.postings WHERE journal_entry_id = {original.Id};
            """);
        var error = Assert.ThrowsAsync<PostgresException>(async () => await tx.CommitAsync());
        Assert.That(error!.MessageText, Does.Contain("exactly compensate"));
    }

    [Test]
    public async Task Deployed_guards_reject_posted_mutation_and_unbalanced_commit()
    {
        var original = await Posted();
        foreach (var sql in new[] { $"UPDATE gl.journal_entries SET description = 'tamper' WHERE id = '{original.Id}'", "DELETE FROM gl.postings", "TRUNCATE gl.journal_entries CASCADE", "DELETE FROM gl.journal_operations",
            $"INSERT INTO gl.postings (id, journal_entry_id, chart_of_accounts_id, line_number, account_id, debit, credit, created_at, created_by, version) SELECT gen_random_uuid(), journal_entry_id, chart_of_accounts_id, 99, account_id, 1, 0, created_at, created_by, gen_random_uuid() FROM gl.postings WHERE journal_entry_id = '{original.Id}' LIMIT 1" })
            Assert.That(Assert.ThrowsAsync<PostgresException>(() => Execute(sql))!.SqlState, Is.EqualTo("P0001"));
        var draft = await Draft();
        Assert.That(Assert.ThrowsAsync<PostgresException>(() => Execute($"INSERT INTO gl.postings (id, journal_entry_id, chart_of_accounts_id, line_number, account_id, debit, credit, created_at, created_by, version) SELECT gen_random_uuid(), journal_entry_id, chart_of_accounts_id, 99, account_id, 'NaN'::numeric, 0, created_at, created_by, gen_random_uuid() FROM gl.postings WHERE journal_entry_id = '{draft.Id}' LIMIT 1"))!.SqlState, Is.EqualTo("23514"));
        await using var db = Db(); await using var transaction = await db.Database.BeginTransactionAsync();
        var badId = Guid.NewGuid();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO gl.journal_entries (id, ledger_id, chart_of_accounts_id, accounting_date, occurrence_date, description, source_effect, status,
                validated_at, validated_by, posted_at, posted_by, created_at, created_by, version)
            SELECT {badId}, ledger_id, chart_of_accounts_id, accounting_date, occurrence_date, 'Invalid SQL', 'original', 'Posted',
                validated_at, validated_by, posted_at, posted_by, created_at, created_by, gen_random_uuid()
            FROM gl.journal_entries WHERE id = {original.Id};
            """);
        Assert.That(Assert.ThrowsAsync<PostgresException>(async () => await transaction.CommitAsync())!.SqlState, Is.EqualTo("P0001"));
    }
}
