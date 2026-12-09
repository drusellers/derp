using System.Data;
using DERP.Abstractions;
using DERP.GL;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DERP.Accounting.Tests;

public sealed partial class GovernedJournalTests
{
    private GlPeriodOperations Periods(string? denied = null, string actor = "controller") =>
        new(source, new Clock(), new Actor(actor), new Access(denied));

    [Test]
    public async Task Future_periods_require_opening_and_permanent_close_is_terminal_with_replay_and_versioned_evidence()
    {
        var periods = Periods(); var id = Guid.NewGuid();
        var created = await periods.CreateYear(id, 2027);
        Assert.That(created.After, Is.EqualTo(AccountingPeriodStatus.Future));
        Assert.That(created.Evaluation.DefinitionVersion, Is.EqualTo(2));
        var january = (await periods.List(2027))[0];
        await using var db = Db(); var commands = Service(db);
        var draft = await commands.Create(new(Guid.NewGuid(), new(2027, 1, 15), "Future funding",
            Lines: [new("1000", 10, 0), new("3000", 0, 10)]));
        Assert.That((await new GlJournalOperations(db).ValidateAsync(draft.Id)).Errors.Single(), Does.Contain("future"));
        Assert.ThrowsAsync<InvalidOperationException>(() => commands.Post(new(draft.Id, draft.Version, Guid.NewGuid())));
        var openId = Guid.NewGuid();
        await periods.Open(openId, january.Id, january.Version, "Explicit opening");
        Assert.That((await periods.Open(openId, january.Id, january.Version, "Explicit opening")).Id, Is.EqualTo(openId));
        Assert.ThrowsAsync<UnauthorizedAccessException>(() => Periods("OpenPeriod").Open(openId, january.Id, january.Version, "Explicit opening"));
        var current = (await periods.Detail(january.Id)).Period;
        var closed = await periods.Close(Guid.NewGuid(), current.Id, current.Version, "Month reviewed");
        Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => periods.PermanentlyClose(Guid.NewGuid(), current.Id, current.Version, "Stale"));
        var permanentId = Guid.NewGuid();
        var permanent = await periods.PermanentlyClose(permanentId, current.Id, closed.ResultingVersion!.Value, "Final lock");
        Assert.That((await periods.PermanentlyClose(permanentId, current.Id, closed.ResultingVersion.Value, "Final lock")).Id, Is.EqualTo(permanentId));
        Assert.ThrowsAsync<OperationBlockedException>(() => periods.Reopen(Guid.NewGuid(), current.Id, permanent.ResultingVersion!.Value, "Cannot reopen"));
        Assert.ThrowsAsync<OperationBlockedException>(() => periods.Open(Guid.NewGuid(), current.Id, permanent.ResultingVersion!.Value, "Cannot open"));
        Assert.That((await new GlJournalOperations(db).ValidateAsync(draft.Id)).Errors.Single(), Does.Contain("permanently closed"));
        Assert.ThrowsAsync<PostgresException>(() => Execute($"UPDATE gl.accounting_periods SET status = 'Open', version = gen_random_uuid() WHERE id = '{current.Id}'"));
        foreach (var sql in new[] { "DELETE FROM gl.period_operations", "TRUNCATE gl.accounting_periods CASCADE", "UPDATE gl.period_operations SET reason = 'tamper'" })
            Assert.That(Assert.ThrowsAsync<PostgresException>(() => Execute(sql))!.SqlState, Is.EqualTo("P0001"));
        Assert.That(GlPeriodDecisions.Graph("ClosePeriod", 1).Nodes.Single(n => n.Id == "state").Label, Is.EqualTo("The period is open?"));
    }

    [Test]
    public async Task Restricted_period_requires_retained_adjustment_intent_and_separate_authorization_not_a_boolean_override()
    {
        var periods = Periods(); var january = (await periods.List(2026))[0];
        var standard = await Draft();
        await periods.Restrict(Guid.NewGuid(), january.Id, january.Version, "Only adjustments now");
        await using var db = Db(); var commands = Service(db);
        Assert.ThrowsAsync<InvalidOperationException>(() => commands.Post(new(standard.Id, standard.Version, Guid.NewGuid())));
        var request = new CreateJournalDraft(Guid.NewGuid(), Date, "Accrual adjustment",
            Lines: [new("1000", 10, 0), new("3000", 0, 10)]);
        Assert.ThrowsAsync<UnauthorizedAccessException>(() => Service(db, "PostAdjustments").CreateAdjustment(request));
        var adjustment = await commands.CreateAdjustment(request);
        Assert.That(adjustment.PostingIntent, Is.EqualTo(JournalPostingIntent.Adjustment));
        Assert.ThrowsAsync<UnauthorizedAccessException>(() => Service(db, "PostAdjustments").CreateAdjustment(request));
        Assert.ThrowsAsync<UnauthorizedAccessException>(() => Service(db, "PostAdjustments").Post(new(adjustment.Id, adjustment.Version, Guid.NewGuid())));
        var lowLevel = await db.JournalEntries.Include(j => j.Postings).SingleAsync(j => j.Id == adjustment.Id);
        lowLevel.Post(new Clock().GetUtcNow(), "controller");
        Assert.ThrowsAsync<UnauthorizedAccessException>(() => db.SaveChangesAsync()); db.ChangeTracker.Clear();
        var post = new PostJournal(adjustment.Id, adjustment.Version, Guid.NewGuid());
        var posted = await commands.Post(post);
        Assert.ThrowsAsync<UnauthorizedAccessException>(() => Service(db, "PostAdjustments").Post(post));
        var reverse = await commands.Reverse(new(Guid.NewGuid(), posted.Id, posted.Version, Guid.NewGuid(), Date, "Reverse adjustment"));
        Assert.That((await commands.Detail(reverse.ResultJournalId)).Journal.PostingIntent, Is.EqualTo(JournalPostingIntent.Adjustment));
        var restricted = (await periods.Detail(january.Id)).Period;
        await periods.Close(Guid.NewGuid(), restricted.Id, restricted.Version, "Adjustments complete");
        var another = await commands.CreateAdjustment(request with { Id = Guid.NewGuid() });
        Assert.ThrowsAsync<InvalidOperationException>(() => commands.Post(new(another.Id, another.Version, Guid.NewGuid())));
    }

    [TestCase(IsolationLevel.ReadCommitted)]
    [TestCase(IsolationLevel.Serializable)]
    public async Task Shared_posting_transaction_excludes_close_until_commit(IsolationLevel isolation)
    {
        var draft = await Draft(); var periods = Periods(); var january = (await periods.List(2026))[0];
        await using var db = Db(); await using var tx = await db.Database.BeginTransactionAsync(isolation);
        await Service(db).Post(new(draft.Id, draft.Version, Guid.NewGuid()));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var close = periods.Close(Guid.NewGuid(), january.Id, january.Version, "After shared posting", timeout.Token);
        await WaitForPeriodLock(timeout.Token); Assert.That(close.IsCompleted, Is.False);
        await tx.CommitAsync(timeout.Token); await close;
        Assert.That((await periods.Detail(january.Id)).Period.Status, Is.EqualTo(AccountingPeriodStatus.Closed));
        await using var inspect = Db(); Assert.That((await inspect.JournalEntries.SingleAsync()).Status, Is.EqualTo(JournalEntryStatus.Posted));
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Standalone_or_shared_post_waits_for_close_and_never_commits_a_financial_effect(bool shared)
    {
        var draft = await Draft(); var january = (await Periods().List(2026))[0];
        await using var locker = await source.OpenConnectionAsync(); await using var closeTx = await locker.BeginTransactionAsync();
        await using (var sql = new NpgsqlCommand("UPDATE gl.accounting_periods SET status = 'Closed', version = gen_random_uuid() WHERE id = @id", locker, closeTx))
        { sql.Parameters.AddWithValue("id", january.Id); await sql.ExecuteNonQueryAsync(); }
        await using var db = Db();
        await using var sharedTx = shared ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable) : null;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var posting = Service(db).Post(new(draft.Id, draft.Version, Guid.NewGuid()), timeout.Token);
        await WaitForPeriodLock(timeout.Token); await closeTx.CommitAsync(timeout.Token);
        try { await posting; Assert.Fail("Closed period must reject posting or invalidate its serializable snapshot."); }
        catch (Exception ex) when (ex is InvalidOperationException || ex is PostgresException { SqlState: "40001" }) { }
        if (sharedTx is not null) await sharedTx.RollbackAsync();
        await using var inspect = Db();
        Assert.That((await inspect.JournalEntries.SingleAsync()).Status, Is.EqualTo(JournalEntryStatus.Draft));
        Assert.That(await inspect.JournalOperations.CountAsync(), Is.EqualTo(1));
        await using var events = Events(); Assert.That(await events.Events.CountAsync(), Is.Zero);
    }

    [Test]
    public async Task Deferred_SQL_guard_rejects_missing_future_and_restricted_standard_periods()
    {
        var original = await Posted(); var periods = Periods();
        await periods.CreateYear(Guid.NewGuid(), 2027);
        var january = (await periods.List(2026))[0];
        await periods.Restrict(Guid.NewGuid(), january.Id, january.Version, "Adjustments only");
        foreach (var date in new[] { "2030-01-15", "2027-01-15", "2026-01-15" })
        {
            var id = Guid.NewGuid();
            var failure = Assert.ThrowsAsync<PostgresException>(() => Execute($"""
                INSERT INTO gl.journal_entries (id, ledger_id, chart_of_accounts_id, accounting_date, occurrence_date, description,
                    source_effect, status, posted_at, posted_by, validated_at, validated_by, created_at, created_by, version, posting_intent)
                SELECT '{id}', ledger_id, chart_of_accounts_id, DATE '{date}', DATE '{date}', 'SQL guard probe', 'original',
                    'Posted', posted_at, posted_by, validated_at, validated_by, created_at, created_by, gen_random_uuid(), 'Standard'
                    FROM gl.journal_entries WHERE id = '{original.Id}';
                INSERT INTO gl.postings (id, journal_entry_id, chart_of_accounts_id, line_number, account_id, debit, credit, created_at, created_by, version)
                SELECT gen_random_uuid(), '{id}', chart_of_accounts_id, line_number, account_id, debit, credit, created_at, created_by, gen_random_uuid()
                    FROM gl.postings WHERE journal_entry_id = '{original.Id}';
                """));
            Assert.That(failure!.SqlState, Is.EqualTo("P0001"));
            Assert.That(failure.MessageText, Does.Contain("open period or an adjustment"));
        }
        await using var db = Db(); Assert.That(await db.JournalEntries.CountAsync(), Is.EqualTo(1));
    }

    private async Task WaitForPeriodLock(CancellationToken ct)
    {
        await using var observer = await source.OpenConnectionAsync(ct);
        while (true)
        {
            await using var query = new NpgsqlCommand("SELECT EXISTS (SELECT 1 FROM pg_stat_activity WHERE datname = current_database() AND wait_event_type = 'Lock' AND query LIKE '%accounting_periods%')", observer);
            if ((bool)(await query.ExecuteScalarAsync(ct))!) return;
            await Task.Delay(20, ct);
        }
    }
}
