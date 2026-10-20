using System.Net;
using System.Text.RegularExpressions;
using DERP.GL;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DERP.Web.Tests;

/// <summary>Creates/drops only a uniquely named disposable GL database.</summary>
[NonParallelizable]
public sealed class GlPageTests
{
    private string connectionString = null!;
    private DerpWebApiTests.DerpWebApplicationFactory factory = null!;
    private HttpClient client = null!;
    private Guid cashId;
    private Guid postedId;
    private Guid draftId;

    [OneTimeSetUp]
    public async Task SetUp()
    {
        var connection = new NpgsqlConnectionStringBuilder(
            Environment.GetEnvironmentVariable("DERP_WEB_TEST_POSTGRES_CONNECTION_STRING")
            ?? "Host=localhost;Port=54329;Username=derp;Password=derp")
        {
            Database = "derp_web_" + Guid.NewGuid().ToString("N")
        };
        connectionString = connection.ConnectionString;
        await using var db = CreateDb();
        await db.Database.EnsureCreatedAsync();
        var cash = new Account("1000", "Cash <reserve>", AccountType.Asset);
        var revenue = new Account("4000", "Revenue", AccountType.Revenue);
        var inactive = new Account("9999", "Inactive account", AccountType.Expense);
        inactive.Deactivate();
        db.AddRange(cash, revenue, inactive);
        var posted = new JournalEntry(new DateOnly(2026, 1, 15), "Posted sale", "receivables", "source-invoice");
        posted.AddPosting(cash.Id, 125.50m, 0);
        posted.AddPosting(revenue.Id, 0, 125.50m);
        posted.Post(new DateTimeOffset(2026, 1, 15, 12, 0, 0, TimeSpan.Zero), "web-test");
        var draft = new JournalEntry(new DateOnly(2026, 1, 16), "Draft excluded");
        draft.AddPosting(cash.Id, 999, 0);
        var future = new JournalEntry(new DateOnly(2026, 2, 1), "Future sale");
        future.AddPosting(cash.Id, 50, 0);
        future.AddPosting(revenue.Id, 0, 50);
        future.Post(new DateTimeOffset(2026, 2, 1, 12, 0, 0, TimeSpan.Zero), "web-test");
        db.AddRange(posted, draft, future);
        for (var i = 0; i < 51; i++)
        {
            db.Add(new Account($"Z{i:D3}", $"Pagination account {i}", AccountType.Expense));
            db.Add(new JournalEntry(new DateOnly(2025, 1, 1), $"Pagination journal {i}"));
        }
        await db.SaveChangesAsync();
        cashId = cash.Id;
        postedId = posted.Id;
        draftId = draft.Id;
        factory = new DerpWebApiTests.DerpWebApplicationFactory(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Derp"] = connectionString,
        });
        client = factory.CreateClient();
    }

    [OneTimeTearDown]
    public async Task TearDown()
    {
        client?.Dispose();
        if (factory is not null) await factory.DisposeAsync();
        if (connectionString is not null)
        {
            await using var db = CreateDb();
            await db.Database.EnsureDeletedAsync();
        }
    }

    [Test]
    public async Task Accounts_render_encoded_names_and_uuid_links()
    {
        var html = await GetHtml("/finance/accounts");
        Assert.Multiple(() =>
        {
            Assert.That(html, Does.Contain("Cash &lt;reserve&gt;"));
            Assert.That(html, Does.Contain("/finance/accounts/" + cashId));
            Assert.That(html, Does.Contain("Inactive"));
        });
        var filtered = await GetHtml("/finance/accounts?Search=4000");
        Assert.Multiple(() =>
        {
            Assert.That(filtered, Does.Contain("Revenue"));
            Assert.That(filtered, Does.Not.Contain("Cash &lt;reserve&gt;"));
        });
    }

    [Test]
    public async Task Ledger_excludes_drafts_and_future_entries_and_links_to_journal()
    {
        var html = await GetHtml($"/finance/accounts/{cashId}?From=2026-01-01&To=2026-01-31");
        Assert.Multiple(() =>
        {
            Assert.That(html, Does.Contain("125.50"));
            Assert.That(html, Does.Contain("/finance/journals/" + postedId));
            Assert.That(html, Does.Not.Contain("Draft excluded"));
            Assert.That(html, Does.Not.Contain("Future sale"));
        });
        var opening = await GetHtml($"/finance/accounts/{cashId}?From=2026-01-16&To=2026-01-31");
        Assert.That(opening, Does.Contain("Opening balance: <strong>125.50</strong>"));
    }

    [Test]
    public async Task Journals_filter_and_details_retain_posting_and_source_metadata()
    {
        var list = await GetHtml("/finance/journals?Status=Posted");
        Assert.Multiple(() =>
        {
            Assert.That(list, Does.Contain("Posted sale"));
            Assert.That(list, Does.Not.Contain("Draft excluded"));
        });
        var detail = await GetHtml("/finance/journals/" + postedId);
        Assert.Multiple(() =>
        {
            Assert.That(detail, Does.Contain("source-invoice"));
            Assert.That(detail, Does.Contain("web-test"));
            Assert.That(detail, Does.Contain("immutable"));
            Assert.That(detail, Does.Contain("/finance/accounts/" + cashId));
            Assert.That(detail, Does.Contain("125.50"));
        });
        var draft = await GetHtml("/finance/journals/" + draftId);
        Assert.That(draft, Does.Contain("these lines do not affect account balances"));
    }

    [Test]
    public async Task Trial_balance_uses_posted_only_as_of_report()
    {
        var html = await GetHtml("/finance/trial-balance?AsOf=2026-01-31");
        Assert.Multiple(() =>
        {
            Assert.That(html, Does.Contain("125.50"));
            Assert.That(html, Does.Not.Contain("999.00"));
            Assert.That(html, Does.Not.Contain("175.50"));
            Assert.That(html, Does.Contain("Difference: 0.00"));
        });
        var prior = await GetHtml("/finance/trial-balance?AsOf=2026-01-14");
        Assert.That(prior, Does.Not.Contain("125.50"));
    }

    [TestCase("/finance/accounts?PageNumber=0")]
    [TestCase("/finance/journals?Status=99")]
    [TestCase("/finance/trial-balance?AsOf=not-a-date")]
    public async Task Invalid_filters_render_validation_without_running_report(string path)
    {
        var html = await GetHtml(path);
        Assert.That(html, Does.Contain("validation-summary-errors"));
    }

    [Test]
    public async Task Reversed_date_range_is_a_validation_error()
    {
        var html = await GetHtml($"/finance/accounts/{cashId}?From=2026-02-01&To=2026-01-01");
        Assert.That(html, Does.Contain("From must not be after To."));
    }

    [TestCase("/finance/accounts/")]
    [TestCase("/finance/journals/")]
    public async Task Unknown_document_returns_html_404(string prefix)
    {
        using var response = await client.GetAsync(prefix + Guid.NewGuid());
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("text/html"));
        });
    }

    [TestCase("/finance/accounts", "accounts")]
    [TestCase("/finance/journals", "journals")]
    public async Task Lists_are_bounded_and_have_working_next_and_previous_links(string path, string collection)
    {
        var first = await GetHtml(path);
        var second = await GetHtml(path + "?PageNumber=2");
        var pattern = "/finance/" + collection + "/[a-f0-9-]{36}";
        Assert.Multiple(() =>
        {
            Assert.That(Regex.Matches(first, pattern).Count, Is.EqualTo(50));
            Assert.That(first, Does.Contain("PageNumber=2"));
            Assert.That(Regex.Matches(second, pattern).Count, Is.EqualTo(4));
            Assert.That(second, Does.Contain("Previous"));
            Assert.That(second, Does.Not.Contain(">Next</a>"));
        });
    }

    [Test]
    public async Task No_matching_accounts_render_an_empty_state()
    {
        var html = await GetHtml("/finance/accounts?Search=does-not-exist");
        Assert.That(html, Does.Contain("No accounts found."));
    }

    private async Task<string> GetHtml(string path)
    {
        using var response = await client.GetAsync(path);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), path);
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("text/html"));
        return await response.Content.ReadAsStringAsync();
    }

    private GlDbContext CreateDb() =>
        new(new DbContextOptionsBuilder<GlDbContext>().UseNpgsql(connectionString).Options);
}
