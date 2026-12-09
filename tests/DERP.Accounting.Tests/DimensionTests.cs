using DERP.GL;
using Microsoft.EntityFrameworkCore;
using Npgsql;
namespace DERP.Accounting.Tests;
public sealed partial class GovernedJournalTests
{
    [Test]
    public async Task Dimension_deactivation_lock_excludes_new_posting_and_does_not_change_history()
    {
        var dimensions = Dimensions(); await using var db = Db(); var ledger = await db.Ledgers.SingleAsync();
        var d = await dimensions.Create(new(Guid.NewGuid(), "COST", "Cost center"));
        var v = await dimensions.CreateValue(new(Guid.NewGuid(), d.Id, "A", "Center A"));
        var set = await dimensions.Resolve(new(ledger.Id, [v.Id]));
        var draft = await Service(db).Create(new(Guid.NewGuid(), Date, "Pending classification",
            Lines: [new("1000", 10, 0, set.Id), new("3000", 0, 10, set.Id)]));
        await using var locker = await source.OpenConnectionAsync(); await using var tx = await locker.BeginTransactionAsync();
        await using (var cmd = new NpgsqlCommand("UPDATE gl.financial_dimension_values SET is_active = false WHERE id = @id", locker, tx))
        { cmd.Parameters.AddWithValue("id", v.Id); await cmd.ExecuteNonQueryAsync(); }
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var post = Service(db).Post(new(draft.Id, draft.Version, Guid.NewGuid()), timeout.Token);
        await using var observer = await source.OpenConnectionAsync(timeout.Token);
        while (true)
        {
            await using var query = new NpgsqlCommand("SELECT EXISTS (SELECT 1 FROM pg_stat_activity WHERE datname=current_database() AND wait_event_type='Lock' AND query LIKE '%financial_dimension_values%')", observer);
            if ((bool)(await query.ExecuteScalarAsync(timeout.Token))!) break;
            await Task.Delay(20, timeout.Token);
        }
        await tx.CommitAsync(); Assert.ThrowsAsync<InvalidOperationException>(async () => await post);
        Assert.That((await Service(db).Detail(draft.Id)).Journal.Status, Is.EqualTo(JournalEntryStatus.Draft));
    }

    private DimensionOperations Dimensions(string? denied = null) => new(source, new Access(denied), new Actor(), new Clock());
    [Test]
    public async Task Canonical_classification_is_order_independent_owned_and_retained_through_deactivation_and_reversal()
    {
        var dimensions = Dimensions(); await using var db = Db(); var ledger = await db.Ledgers.SingleAsync();
        var department = await dimensions.Create(new(Guid.NewGuid(), " dept ", "Department"));
        var project = await dimensions.Create(new(Guid.NewGuid(), "project", "Project"));
        var sales = await dimensions.CreateValue(new(Guid.NewGuid(), department.Id, "sales", "Sales"));
        var research = await dimensions.CreateValue(new(Guid.NewGuid(), project.Id, "r1", "Research"));
        var set = await dimensions.Resolve(new(ledger.Id, [sales.Id, research.Id]));
        Assert.That((await dimensions.Resolve(new(ledger.Id, [research.Id, sales.Id]))).Id, Is.EqualTo(set.Id));
        Assert.ThrowsAsync<ArgumentException>(() => dimensions.Resolve(new(ledger.Id, [sales.Id, sales.Id])));
        var other = await dimensions.CreateValue(new(Guid.NewGuid(), department.Id, "other", "Other"));
        Assert.ThrowsAsync<ArgumentException>(() => dimensions.Resolve(new(ledger.Id, [sales.Id, other.Id])));
        Assert.ThrowsAsync<ArgumentException>(() => dimensions.Resolve(new(Guid.NewGuid(), [])));
        Assert.ThrowsAsync<UnauthorizedAccessException>(() => Dimensions("MaintainDimensions").Resolve(new(ledger.Id, [])));
        var draft = await Service(db).Create(new(Guid.NewGuid(), Date, "Classified funding", Lines: [new("1000", 100, 0, set.Id), new("3000", 0, 100, set.Id)]));
        var posted = await Service(db).Post(new(draft.Id, draft.Version, Guid.NewGuid()));
        await dimensions.ActivateValue(new(sales.Id, sales.Version, false));
        var invalid = await Service(db).Create(new(Guid.NewGuid(), Date, "Inactive classification", Lines: [new("1000", 1, 0, set.Id), new("3000", 0, 1, set.Id)]));
        Assert.That((await new GlJournalOperations(db).ValidateAsync(invalid.Id)).CanPost, Is.False);
        Assert.ThrowsAsync<InvalidOperationException>(() => Service(db).Post(new(invalid.Id, invalid.Version, Guid.NewGuid())));
        var receipt = await Service(db).Reverse(new(Guid.NewGuid(), posted.Id, posted.Version, Guid.NewGuid(), Date.AddDays(1), "Undo classified funding"));
        var reversal = await Service(db).Detail(receipt.ResultJournalId);
        Assert.That(reversal.Journal.Postings.Select(p => p.DimensionSetId), Is.All.EqualTo(set.Id));
        var trial = await new GlReports(db).TrialBalanceAsync(Date.AddDays(1), dimensionSetId: set.Id);
        Assert.That(trial.Accounts.Sum(a => Math.Abs(a.SignedBalance)), Is.Zero);
        Assert.That((await dimensions.List()).Values.Single(v => v.Id == sales.Id).Name, Is.EqualTo("Sales"));
        Assert.ThrowsAsync<PostgresException>(() => Execute($"DELETE FROM gl.dimension_set_members WHERE dimension_set_id = '{set.Id}'"));
    }
}
