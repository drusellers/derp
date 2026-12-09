using DERP.Abstractions;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DERP.GL.Tests;

[NonParallelizable]
public sealed class FinancialBooksTests
{
    private string connectionString = null!;
    private NpgsqlDataSource source = null!;
    private sealed class Actor(string id = "controller") : ICurrentActor { public string ActorId => id; }
    private sealed class Access(string? denied = null) : IOperationAuthorizer
    { public Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken cancellationToken = default) => Task.FromResult(operation != denied); }
    private FinancialBooksOperations Service(string? denied = null, string actor = "controller") => new(source, TimeProvider.System, new Actor(actor), new Access(denied));
    private GlDbContext Db() => new(new DbContextOptionsBuilder<GlDbContext>().UseNpgsql(connectionString).Options);
    private static InitializeFinancialBooks Request() => new(Guid.NewGuid(), Guid.NewGuid(), "Distribution LLC", Guid.NewGuid(), "Primary",
        Guid.NewGuid(), "US chart", Guid.NewGuid(), "Calendar year");

    [SetUp]
    public async Task Setup()
    {
        var settings = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("DERP_GL_TEST_POSTGRES_CONNECTION_STRING")
            ?? "Host=localhost;Port=54329;Username=derp;Password=derp") { Database = "derp_books_test_" + Guid.NewGuid().ToString("N") };
        connectionString = settings.ConnectionString;
        source = NpgsqlDataSource.Create(connectionString);
        await using var db = Db(); await db.Database.EnsureCreatedAsync();
    }
    [TearDown]
    public async Task Cleanup()
    {
        await source.DisposeAsync();
        await using var db = Db(); await db.Database.EnsureDeletedAsync();
    }

    [Test]
    public async Task Explicit_setup_retains_ownership_and_creates_no_periods_or_balances()
    {
        Assert.That(await Service().Get(), Is.Null);
        var request = Request();
        var books = await Service().Initialize(request);
        Assert.Multiple(() =>
        {
            Assert.That(books.Ledger.Id, Is.EqualTo(request.LedgerId));
            Assert.That(books.Ledger.LegalEntityId, Is.EqualTo(books.LegalEntity.Id));
            Assert.That(books.Chart.LegalEntityId, Is.EqualTo(books.LegalEntity.Id));
            Assert.That(books.Calendar.Kind, Is.EqualTo("CalendarMonths"));
            Assert.That(books.Ledger.FunctionalCurrency, Is.EqualTo("USD"));
        });
        await using var db = Db();
        Assert.That(await db.AccountingPeriods.CountAsync(), Is.Zero);
        Assert.That(await db.JournalEntries.CountAsync(), Is.Zero);
        Assert.That(await db.Accounts.CountAsync(), Is.Zero);
        Assert.That(await db.FinancialBooksOperations.CountAsync(), Is.EqualTo(1));
        Assert.That((await Service().Get())!.Ledger.Id, Is.EqualTo(request.LedgerId));
    }

    [Test]
    public async Task Setup_replay_is_concurrent_safe_and_bound_to_request_and_actor()
    {
        var request = Request();
        var results = await Task.WhenAll(Service().Initialize(request), Service().Initialize(request));
        Assert.That(results.Select(r => r.Ledger.Id).Distinct().Count(), Is.EqualTo(1));
        Assert.ThrowsAsync<InvalidOperationException>(() => Service().Initialize(request with { LedgerName = "Changed" }));
        Assert.ThrowsAsync<InvalidOperationException>(() => Service(actor: "other").Initialize(request));
        Assert.ThrowsAsync<InvalidOperationException>(() => Service().Initialize(Request()));
        Assert.ThrowsAsync<UnauthorizedAccessException>(() => Service("ConfigureLedger").Initialize(request));
    }

    [TestCase("EUR", "Accrual")]
    [TestCase("USD", "Cash")]
    public void Unsupported_books_are_rejected(string currency, string basis) =>
        Assert.Throws<ArgumentException>(() => Service().Initialize(Request() with { Currency = currency, AccountingBasis = basis }));

    [Test]
    public async Task Read_and_setup_authorization_are_independent()
    {
        Assert.ThrowsAsync<UnauthorizedAccessException>(() => Service("ConfigureLegalEntity").Initialize(Request()));
        Assert.That(await Service().Get(), Is.Null);
        await Service().Initialize(Request());
        Assert.ThrowsAsync<UnauthorizedAccessException>(() => Service("ReadLegalEntity").Get());
        Assert.ThrowsAsync<UnauthorizedAccessException>(() => Service("ReadLedger").Get());
    }

    [Test]
    public async Task Missing_books_fail_closed_and_new_accounts_and_journals_resolve_only_the_configured_owner()
    {
        await using (var missing = Db())
        {
            missing.Accounts.Add(new("1000", "Cash", AccountType.Asset));
            Assert.ThrowsAsync<InvalidOperationException>(() => missing.SaveChangesAsync());
        }
        var request = Request();
        await Service().Initialize(request);
        await using var db = Db();
        var cash = new Account("1000", "Cash", AccountType.Asset);
        var equity = new Account("3000", "Equity", AccountType.Equity);
        db.AddRange(cash, equity); await db.SaveChangesAsync();
        Assert.That(cash.ChartOfAccountsId, Is.EqualTo(request.ChartOfAccountsId));
        var journal = new JournalEntry(new(2026, 1, 1), "Opening draft");
        journal.AddPosting(cash.Id, 100, 0); journal.AddPosting(equity.Id, 0, 100);
        db.Add(journal); await db.SaveChangesAsync();
        Assert.That(journal.LedgerId, Is.EqualTo(request.LedgerId));
        Assert.That(journal.Postings.All(p => p.ChartOfAccountsId == request.ChartOfAccountsId), Is.True);
        db.ChangeTracker.Clear();
        db.Add(new JournalEntry(new(2026, 1, 1), "Wrong books", ledgerId: Guid.NewGuid()));
        Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
    }

    [Test]
    public async Task Explicit_wrong_chart_cannot_be_assigned_to_a_new_account()
    {
        await Service().Initialize(Request());
        await using var db = Db();
        db.Add(new Account("1000", "Wrong chart", AccountType.Asset, Guid.NewGuid()));
        Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
    }

    [Test]
    public async Task Direct_context_mutations_cannot_remove_definitions_or_history()
    {
        await Service().Initialize(Request());
        await using var db = Db();
        db.Remove(await db.Ledgers.SingleAsync());
        Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        db.ChangeTracker.Clear();
        db.Remove(await db.FinancialBooksOperations.SingleAsync());
        Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
    }
}
