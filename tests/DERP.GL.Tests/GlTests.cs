using DERP.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace DERP.GL.Tests;

public sealed class JournalEntryTests
{
    [Test]
    public void Balanced_entry_posts_once_and_then_rejects_changes()
    {
        var journal = NewJournal();
        journal.AddPosting(Guid.NewGuid(), 100, 0);
        journal.AddPosting(Guid.NewGuid(), 0, 60);
        journal.AddPosting(Guid.NewGuid(), 0, 40);
        journal.Post(DateTimeOffset.UtcNow, "tester");
        Assert.Multiple(() =>
        {
            Assert.That(journal.Status, Is.EqualTo(JournalEntryStatus.Posted));
            Assert.That(journal.Postings.Select(p => p.LineNumber), Is.EqualTo(new[] { 1, 2, 3 }));
            Assert.That(journal.PostedBy, Is.EqualTo("tester"));
            Assert.Throws<InvalidOperationException>(() => journal.AddPosting(Guid.NewGuid(), 1, 0));
            Assert.Throws<InvalidOperationException>(() => journal.Post(DateTimeOffset.UtcNow, "tester"));
        });
    }

    [TestCase(0, 0)]
    [TestCase(1, 1)]
    [TestCase(-1, 0)]
    [TestCase(0, -1)]
    [TestCase(1.001, 0)]
    public void Invalid_posting_amounts_are_rejected(decimal debit, decimal credit) =>
        Assert.Throws<ArgumentException>(() => NewJournal().AddPosting(Guid.NewGuid(), debit, credit));

    [Test]
    public void Empty_single_line_and_unbalanced_entries_cannot_post()
    {
        var journal = NewJournal();
        Assert.Throws<InvalidOperationException>(() => journal.Post(DateTimeOffset.UtcNow, "tester"));
        journal.AddPosting(Guid.NewGuid(), 10, 0);
        Assert.Throws<InvalidOperationException>(() => journal.Post(DateTimeOffset.UtcNow, "tester"));
        journal.AddPosting(Guid.NewGuid(), 0, 9);
        Assert.Throws<InvalidOperationException>(() => journal.Post(DateTimeOffset.UtcNow, "tester"));
        Assert.That(journal.Status, Is.EqualTo(JournalEntryStatus.Draft));
    }

    [Test]
    public void Source_identity_requires_both_parts() =>
        Assert.Throws<ArgumentException>(() => new JournalEntry(new DateOnly(2026, 1, 1), "Invoice", "receivables"));

    internal static JournalEntry NewJournal(string? source = null) =>
        new(new DateOnly(2026, 1, 15), "Invoice", source is null ? null : "receivables", source);
}

[TestFixture]
[NonParallelizable]
public sealed class GlPostgresTests
{
    private static string ConnectionString => Environment.GetEnvironmentVariable("DERP_GL_TEST_POSTGRES_CONNECTION_STRING")
        ?? "Host=localhost;Port=54329;Database=derp_gl_test;Username=derp;Password=derp;Include Error Detail=true";
    private ServiceProvider services = null!;

    [SetUp]
    public async Task SetUp()
    {
        var collection = new ServiceCollection();
        collection.AddDerpGl(o => { o.ConnectionString = ConnectionString; o.EnableRetryOnFailure = false; });
        services = collection.BuildServiceProvider(validateScopes: true);
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<GlDbContext>();
        await db.Database.EnsureDeletedAsync();
        await db.Database.EnsureCreatedAsync();
        await DERP.Testing.AccountingPeriodTestSetup.CreateYear(ConnectionString);
    }

    [TearDown]
    public async Task TearDown() => await services.DisposeAsync();

    [Test]
    public async Task Schema_constraints_auditing_and_balanced_posting_round_trip()
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<GlDbContext>();
        var (ar, revenue) = AddAccounts(db);
        var journal = JournalEntryTests.NewJournal("INV-1");
        journal.AddPosting(ar.Id, 100, 0);
        journal.AddPosting(revenue.Id, 0, 100);
        db.Add(journal);
        await db.SaveChangesAsync();
        journal.Post(DateTimeOffset.UtcNow, "tester");
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var stored = await db.JournalEntries.Include(j => j.Postings).SingleAsync();
        Assert.Multiple(() =>
        {
            Assert.That(db.Model.FindEntityType(typeof(JournalEntry))!.GetSchema(), Is.EqualTo("gl"));
            Assert.That(stored.Postings.Count, Is.EqualTo(2));
            Assert.That(stored.Status, Is.EqualTo(JournalEntryStatus.Posted));
            Assert.That(stored.CreatedBy, Is.EqualTo("system"));
            Assert.That(stored.Postings.Sum(p => p.Debit - p.Credit), Is.Zero);
        });
    }

    [Test]
    public async Task Inactive_accounts_cannot_be_posted()
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<GlDbContext>();
        var (ar, revenue) = AddAccounts(db);
        revenue.Deactivate();
        var journal = JournalEntryTests.NewJournal();
        journal.AddPosting(ar.Id, 100, 0);
        journal.AddPosting(revenue.Id, 0, 100);
        journal.Post(DateTimeOffset.UtcNow, "tester");
        db.Add(journal);
        Assert.ThrowsAsync<InvalidOperationException>(async () => await db.SaveChangesAsync());
    }

    [Test]
    public async Task Posted_entries_and_child_insertions_are_protected_at_save_boundary()
    {
        var id = await SeedPostedJournal();
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<GlDbContext>();
        var journal = await db.JournalEntries.SingleAsync(j => j.Id == id);
        journal.ModifiedBy = "tampered";
        Assert.ThrowsAsync<InvalidOperationException>(async () => await db.SaveChangesAsync());
        db.ChangeTracker.Clear();
        journal = await db.JournalEntries.SingleAsync(j => j.Id == id);
        db.Remove(journal);
        Assert.ThrowsAsync<InvalidOperationException>(async () => await db.SaveChangesAsync());
        db.ChangeTracker.Clear();
        // A detached draft with the same ID must not bypass posted immutability.
        var replacement = JournalEntryTests.NewJournal();
        replacement.Id = id;
        replacement.AddPosting(await db.Accounts.Select(a => a.Id).FirstAsync(), 1, 0);
        db.AddRange(replacement.Postings);
        Assert.ThrowsAsync<InvalidOperationException>(async () => await db.SaveChangesAsync());
    }

    [Test]
    public async Task Stale_draft_cannot_append_after_another_context_posts()
    {
        Guid id;
        await using (var scope = services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<GlDbContext>();
            var (ar, revenue) = AddAccounts(db);
            var draft = JournalEntryTests.NewJournal();
            draft.AddPosting(ar.Id, 100, 0);
            draft.AddPosting(revenue.Id, 0, 100);
            db.Add(draft);
            await db.SaveChangesAsync();
            id = draft.Id;
        }
        await using var scope1 = services.CreateAsyncScope();
        await using var scope2 = services.CreateAsyncScope();
        var db1 = scope1.ServiceProvider.GetRequiredService<GlDbContext>();
        var db2 = scope2.ServiceProvider.GetRequiredService<GlDbContext>();
        var stale = await db1.JournalEntries.Include(j => j.Postings).SingleAsync(j => j.Id == id);
        var current = await db2.JournalEntries.Include(j => j.Postings).SingleAsync(j => j.Id == id);
        current.Post(DateTimeOffset.UtcNow, "tester");
        await db2.SaveChangesAsync();
        stale.AddPosting(stale.Postings.First().AccountId, 1, 0);
        Assert.ThrowsAsync<InvalidOperationException>(async () => await db1.SaveChangesAsync());
    }

    [Test]
    public async Task Database_rejects_duplicate_accounts_source_documents_and_invalid_amounts()
    {
        await SeedPostedJournal();
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<GlDbContext>();
        db.Add(new Account("1100", "Duplicate", AccountType.Asset));
        Assert.ThrowsAsync<DbUpdateException>(async () => await db.SaveChangesAsync());
        db.ChangeTracker.Clear();
        db.Add(JournalEntryTests.NewJournal("INV-1"));
        Assert.ThrowsAsync<DbUpdateException>(async () => await db.SaveChangesAsync());
        db.ChangeTracker.Clear();
        var lineId = await db.Postings.Select(p => p.Id).FirstAsync();
        var exception = Assert.ThrowsAsync<PostgresException>(async () =>
            await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE gl.postings SET debit = -1 WHERE id = {lineId}"));
        Assert.That(exception!.SqlState, Is.EqualTo(PostgresErrorCodes.CheckViolation));
    }

    [Test]
    public async Task Concurrent_draft_appends_use_aggregate_concurrency()
    {
        Guid id;
        await using (var scope = services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<GlDbContext>();
            AddAccounts(db);
            var draft = JournalEntryTests.NewJournal();
            db.Add(draft);
            db.SaveChanges(); // synchronous save uses the same guards
            id = draft.Id;
        }
        await using var firstScope = services.CreateAsyncScope();
        await using var secondScope = services.CreateAsyncScope();
        var first = firstScope.ServiceProvider.GetRequiredService<GlDbContext>();
        var second = secondScope.ServiceProvider.GetRequiredService<GlDbContext>();
        var a = await first.JournalEntries.Include(j => j.Postings).SingleAsync(j => j.Id == id);
        var b = await second.JournalEntries.Include(j => j.Postings).SingleAsync(j => j.Id == id);
        var accountId = await first.Accounts.Select(x => x.Id).FirstAsync();
        a.AddPosting(accountId, 1, 0);
        b.AddPosting(accountId, 2, 0);
        await first.SaveChangesAsync();
        Assert.ThrowsAsync<DbUpdateConcurrencyException>(async () => await second.SaveChangesAsync());
    }

    private async Task<Guid> SeedPostedJournal()
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<GlDbContext>();
        var (ar, revenue) = AddAccounts(db);
        var journal = JournalEntryTests.NewJournal("INV-1");
        journal.AddPosting(ar.Id, 100, 0);
        journal.AddPosting(revenue.Id, 0, 100);
        journal.Post(DateTimeOffset.UtcNow, "tester");
        db.Add(journal);
        await db.SaveChangesAsync();
        return journal.Id;
    }

    private static (Account Ar, Account Revenue) AddAccounts(GlDbContext db)
    {
        var ar = new Account("1100", "Accounts Receivable", AccountType.Asset);
        var revenue = new Account("4000", "Sales Revenue", AccountType.Revenue);
        db.AddRange(ar, revenue);
        return (ar, revenue);
    }
}
