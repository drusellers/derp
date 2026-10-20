using System.Data.Common;
using DERP.Data;
using DERP.Migrations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using ParadeDB.EntityFrameworkCore.Extensions;

namespace DERP.Customers.Tests;

public sealed class CustomerSearchTranslationTests
{
    internal static DbContextOptions<CustomersDbContext> Options(string connectionString, params IInterceptor[] interceptors) =>
        new DbContextOptionsBuilder<CustomersDbContext>()
            .UseDerpDatabase(new DerpDataOptions { ConnectionString = connectionString, EnableRetryOnFailure = false })
            .AddInterceptors(interceptors).Options;

    [Test]
    public void Search_translates_matching_score_filters_and_pagination_to_parameterized_sql()
    {
        using var db = new CustomersDbContext(Options(ModuleContexts.DesignTimeConnection));
        var sql = db.Customers.SearchCustomers("not-a-literal")
            .Where(c => c.Email != null).Skip(5).Take(20).ToQueryString();
        Assert.Multiple(() =>
        {
            Assert.That(sql, Does.Contain("||| @text"));
            Assert.That(sql, Does.Contain("pdb.score(c.id)"));
            Assert.That(sql, Does.Contain("c.is_active").And.Contain("c.email IS NOT NULL"));
            Assert.That(sql, Does.Contain("ORDER BY pdb.score(c.id) DESC, c.id"));
            Assert.That(sql, Does.Contain("LIMIT @").And.Contain("OFFSET @"));
            Assert.That(sql, Does.Not.Contain("COALESCE"));
        });
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase(" \t\n")]
    public void Blank_text_is_rejected_before_execution(string? text)
    {
        using var db = new CustomersDbContext(Options(ModuleContexts.DesignTimeConnection));
        Assert.That(() => db.Customers.SearchCustomers(text!), Throws.InstanceOf<ArgumentException>());
    }

    [Test]
    public void Null_source_is_rejected() =>
        Assert.That(() => CustomerSearchExtensions.SearchCustomers(null!, "test"), Throws.ArgumentNullException);
}

[TestFixture]
[NonParallelizable]
public sealed class CustomerSearchPostgresTests
{
    private string connectionString = null!;
    private CustomersDbContext db = null!;
    private readonly QueryCapture capture = new();

    [OneTimeSetUp]
    public async Task CreateIsolatedDatabase()
    {
        var settings = new NpgsqlConnectionStringBuilder(
            Environment.GetEnvironmentVariable("DERP_CUSTOMERS_TEST_POSTGRES_CONNECTION_STRING")
            ?? ModuleContexts.DesignTimeConnection)
        {
            Database = "derp_customer_search_" + Guid.NewGuid().ToString("N")
        };
        connectionString = settings.ConnectionString;
        await using var system = new SystemDbContext(ModuleContexts.Options<SystemDbContext>(SystemDbContext.Schema, connectionString));
        await system.Database.MigrateAsync();
        await using var model = new CustomersDbContext(CustomerSearchTranslationTests.Options(connectionString));
        await model.GetService<IRelationalDatabaseCreator>().CreateTablesAsync();
    }

    [SetUp]
    public async Task ClearFixtureData()
    {
        db = new CustomersDbContext(CustomerSearchTranslationTests.Options(connectionString, capture));
        await db.Database.ExecuteSqlRawAsync("DELETE FROM customers.customers");
    }

    [TearDown]
    public async Task DisposeContext() => await db.DisposeAsync();

    [OneTimeTearDown]
    public async Task DropOnlyGeneratedDatabase()
    {
        if (connectionString is null) return;
        await using var system = new SystemDbContext(ModuleContexts.Options<SystemDbContext>(SystemDbContext.Schema, connectionString));
        await system.Database.EnsureDeletedAsync();
    }

    [TestCase("search")]
    [TestCase("distinctive")]
    [TestCase("MIRA")]
    [TestCase("quartz")]
    [TestCase("0198")]
    [TestCase("search-017")]
    [TestCase("invoices@quartz.example")]
    [TestCase("+1 (212) 555-0198")]
    [TestCase("  distinctive missingtoken  ")]
    public async Task Matches_any_token_across_each_field_with_simple_case_insensitive_tokenization(string text)
    {
        var customer = new Customer("SEARCH-017", "Distinctive Works");
        customer.UpdateContact("Mira", "invoices@quartz.example", "+1 (212) 555-0198");
        db.Add(customer);
        await db.SaveChangesAsync();
        var hits = await db.Customers.SearchCustomers(text).Take(20).ToListAsync();
        Assert.That(hits.Select(h => h.Id), Is.EqualTo(new[] { customer.Id }));
        Assert.That(hits[0].Score, Is.GreaterThan(0));
        Assert.That(db.ChangeTracker.Entries<CustomerSearchHit>(), Is.Empty);
    }

    [Test]
    public async Task Null_contacts_no_matches_and_active_default_with_explicit_opt_in()
    {
        var active = new Customer("ACTIVE", "Copper Trading");
        var inactive = new Customer("INACTIVE", "Copper Trading");
        inactive.Deactivate();
        db.AddRange(active, inactive);
        await db.SaveChangesAsync();
        Assert.That((await db.Customers.SearchCustomers("copper").Take(20).ToListAsync()).Select(h => h.Id), Is.EqualTo(new[] { active.Id }));
        Assert.That(await db.Customers.SearchCustomers("copper", includeInactive: true).CountAsync(), Is.EqualTo(2));
        Assert.That(await db.Customers.SearchCustomers("absenttoken").Take(20).ToListAsync(), Is.Empty);
        Assert.That(await db.Customers.SearchCustomers("copp").Take(20).ToListAsync(), Is.Empty, "No substring/autocomplete semantics.");
    }

    [TestCase("name:absenttoken")]
    [TestCase("'; DROP TABLE customers.customers; --")]
    [TestCase("\"distinctive\" OR absenttoken:*")]
    public async Task Parser_like_text_is_tokenized_and_sent_as_a_parameter(string text)
    {
        db.Add(new Customer("ONE", "Distinctive"));
        await db.SaveChangesAsync();
        var hits = await db.Customers.SearchCustomers(text).Take(20).ToListAsync();
        Assert.Multiple(() =>
        {
            Assert.That(hits.Count, Is.EqualTo(text.Contains("distinctive", StringComparison.Ordinal) ? 1 : 0));
            Assert.That(capture.CommandText, Does.Not.Contain(text));
            Assert.That(capture.Parameters, Does.Contain(text));
            Assert.That(capture.CommandText, Does.Contain("||| @text").And.Contain("LIMIT @"));
        });
        Assert.That(await db.Customers.CountAsync(), Is.EqualTo(1));
    }

    [Test]
    public async Task Stable_ranked_pagination_and_relational_composition_stay_on_server()
    {
        db.AddRange(Enumerable.Range(1, 4).Select(n => new Customer("TIE-" + n, "Equal token")));
        await db.SaveChangesAsync();
        var all = await db.Customers.SearchCustomers("equal").Where(h => h.Number.StartsWith("TIE-")).Take(20).ToListAsync();
        Assert.That(all.Select(h => h.Id), Is.Ordered);
        var first = await db.Customers.SearchCustomers("equal").Take(2).ToListAsync();
        var second = await db.Customers.SearchCustomers("equal").Skip(2).Take(2).ToListAsync();
        Assert.That(first.Concat(second).Select(h => h.Id), Is.EqualTo(all.Select(h => h.Id)));
        Assert.That(capture.CommandText, Does.Contain("ORDER BY pdb.score(c.id) DESC, c.id").And.Contain("OFFSET @"));
    }

    [Test]
    public async Task Direct_official_linq_supports_any_all_and_relative_relevance()
    {
        var strongest = new Customer("STRONG", "copper copper copper");
        var weaker = new Customer("WEAK", "copper silver bronze iron zinc");
        db.AddRange(strongest, weaker);
        await db.SaveChangesAsync();
        var text = "copper";
        var hits = await db.Customers.Where(c => EF.Functions.MatchAny(c.Name, text))
            .Select(c => new { c.Id, Score = EF.Functions.Score(c.Id) })
            .OrderByDescending(c => c.Score).Take(20).ToListAsync();
        Assert.That(hits[0].Id, Is.EqualTo(strongest.Id));
        Assert.That(hits[0].Score, Is.GreaterThan(hits[1].Score));
        Assert.That(await db.Customers.Where(c => EF.Functions.MatchAll(c.Name, "copper silver")).Select(c => c.Id).ToListAsync(),
            Is.EqualTo(new[] { weaker.Id }));
    }

    [Test]
    public async Task Committed_edits_renumbering_and_activation_update_search_without_changing_identity()
    {
        var customer = new Customer("OLD-KEY", "Oldname");
        customer.UpdateContact("Oldcontact", "oldemail@example.com", "11111");
        db.Add(customer);
        await db.SaveChangesAsync();
        Assert.That(await db.Customers.SearchCustomers("oldname").CountAsync(), Is.EqualTo(1));
        customer.Rename("Newname");
        customer.ChangeNumber("NEW-KEY");
        customer.UpdateContact("Newcontact", "newemail@example.com", "99999");
        customer.Deactivate();
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        Assert.That(await db.Customers.SearchCustomers("newname").CountAsync(), Is.Zero);
        Assert.That(await db.Customers.SearchCustomers("oldname oldcontact oldemail 11111", true).CountAsync(), Is.Zero);
        var hit = await db.Customers.SearchCustomers("newname newcontact newemail 99999", true).SingleAsync();
        Assert.That(hit.Id, Is.EqualTo(customer.Id));
        Assert.That(hit.Number, Is.EqualTo("NEW-KEY"));
        var exact = await db.Customers.SingleAsync(c => c.Number == Customer.NormalizeNumber(" new-key "));
        Assert.That(exact.Id, Is.EqualTo(customer.Id));
        exact.Activate();
        await db.SaveChangesAsync();
        Assert.That(await db.Customers.SearchCustomers("newname").CountAsync(), Is.EqualTo(1));
    }

    private sealed class QueryCapture : DbCommandInterceptor
    {
        public string CommandText { get; private set; } = "";
        public object?[] Parameters { get; private set; } = [];

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            CommandText = command.CommandText;
            Parameters = command.Parameters.Cast<DbParameter>().Select(p => p.Value).ToArray();
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }
}
