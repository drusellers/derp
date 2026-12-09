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
        await DERP.Testing.AccountingPeriodTestSetup.CreateYear(connectionString);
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
    public async Task Accounts_group_page_matches_into_native_type_folders_with_a_ledger_guide()
    {
        var html = await GetHtml("/finance/accounts");
        var folders = Regex.Matches(html, """<details class="account-folder" open>.*?</details>""", RegexOptions.Singleline);
        Assert.Multiple(() =>
        {
            Assert.That(folders.Count, Is.EqualTo(3));
            Assert.That(folders[0].Value, Does.Contain("<span>Asset</span>").And.Contain("Cash &lt;reserve&gt;"));
            Assert.That(folders[1].Value, Does.Contain("<span>Revenue</span>"));
            Assert.That(folders[2].Value, Does.Contain("<span>Expense</span>").And.Contain("Inactive account"));
            Assert.That(html, Does.Contain("counts show matches on this page"));
            Assert.That(html, Does.Contain("5000–5999</td><td>Cost of Goods Sold (COGS)</td><td>Debit"));
            Assert.That(html, Does.Contain("6000–6999</td><td>Operating Expenses</td><td>Debit"));
            Assert.That(html, Does.Contain("9000–9999"));
            Assert.That(html, Does.Contain("does not enable automatic COGS posting"));
            Assert.That(html, Does.Contain("aria-labelledby=\"chart-guide-title\""));
            foreach (var type in Enum.GetNames<AccountType>())
                Assert.That(html, Does.Contain($"<dt>{type}</dt>"));
            Assert.That(html, Does.Contain("href=\"/functional-design/learn/general-ledger\""));
        });
        var filtered = await GetHtml("/finance/accounts?Search=4000");
        Assert.Multiple(() =>
        {
            Assert.That(Regex.Matches(filtered, "class=\"account-folder\"").Count, Is.EqualTo(1));
            Assert.That(filtered, Does.Contain("1 account on this page"));
            Assert.That(filtered, Does.Not.Contain("<span>Asset</span>"));
        });
        var empty = await GetHtml("/finance/accounts?Search=does-not-exist");
        Assert.That(empty, Does.Not.Contain("class=\"account-folder\""));
    }

    [TestCase("/finance/accounts", null, true)]
    [TestCase("/finance/accounts", "hidden", false)]
    [TestCase("/finance/accounts", "visible", true)]
    [TestCase("/finance/accounts", "invalid", true)]
    [TestCase("/finance/journals", null, true)]
    [TestCase("/finance/journals", "hidden", false)]
    [TestCase("/finance/journals", "visible", true)]
    [TestCase("/finance/journals", "invalid", true)]
    public async Task Learning_panel_renders_the_shared_cookie_preference_without_hiding_business_content(
        string path, string? preference, bool open)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        if (preference is not null) request.Headers.Add("Cookie", "derp.learning=" + preference);
        using var response = await client.SendAsync(request);
        var html = await response.Content.ReadAsStringAsync();
        var panel = Regex.Match(html, """<details class="learning-panel__disclosure"[^>]*>""");
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(panel.Success, Is.True);
            Assert.That(panel.Value.Contains("open="), Is.EqualTo(open));
            Assert.That(html, Does.Contain("Show learning").And.Contain("Hide learning"));
            Assert.That(html, Does.Contain("/js/learning-panel.js?v="));
            Assert.That(html, Does.Contain(path == "/finance/accounts" ? "Cash &lt;reserve&gt;" : "Posted sale"));
            Assert.That(html, Does.Contain("PageNumber=2"));
        });
    }

    [Test]
    public async Task Journal_learning_explains_entry_postings_and_balanced_example_without_commands()
    {
        var html = await GetHtml("/finance/journals");
        var panel = Regex.Match(html, """<aside class="learning-panel".*?</aside>""", RegexOptions.Singleline).Value;
        Assert.Multiple(() =>
        {
            Assert.That(panel, Does.Contain("Anatomy of a journal entry"));
            Assert.That(panel, Does.Contain("individual lines called <strong>postings</strong>"));
            Assert.That(panel, Does.Contain("Accounting date").And.Contain("Description").And.Contain("Status").And.Contain("Source"));
            Assert.That(panel, Does.Contain("One entry, two postings"));
            Assert.That(panel, Does.Contain("at least two lines, equal total debits and credits"));
            Assert.That(panel, Does.Contain("Drafts may be incomplete or unbalanced"));
            Assert.That(panel, Does.Contain("cannot be edited"));
            Assert.That(panel, Does.Contain("Business occurrence date").And.Contain("System recording time").And.Contain("Validated").And.Contain("compensating reversal"));
            Assert.That(panel, Does.Contain("href=\"/finance/accounts\""));
            Assert.That(panel, Does.Not.Contain("<form").And.Not.Contain("<input"));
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
    public async Task Manual_draft_account_dropdown_lists_active_encoded_accounts_with_number_values()
    {
        var html = await GetHtml("/finance/journals/" + draftId);
        var choices = Regex.Match(html, """<datalist id="posting-account-options">.*?</datalist>""", RegexOptions.Singleline).Value;
        Assert.Multiple(() =>
        {
            Assert.That(html, Does.Contain("list=\"posting-account-options\""));
            Assert.That(html, Does.Contain("Search by account number or name."));
            Assert.That(html, Does.Contain("role=\"group\" aria-labelledby=\"posting-accounts-Asset\""));
            Assert.That(html, Does.Contain("role=\"group\" aria-labelledby=\"posting-accounts-Revenue\""));
            Assert.That(html, Does.Contain("role=\"group\" aria-labelledby=\"posting-accounts-Expense\""));
            Assert.That(html, Does.Contain("/js/journal-account-picker.js?v="));
            Assert.That(choices, Does.Contain("value=\"1000\"").And.Contain("Cash &lt;reserve&gt;"));
            Assert.That(choices, Does.Contain("value=\"4000\""));
            Assert.That(choices, Does.Not.Contain("9999").And.Not.Contain("Inactive account"));
            Assert.That(choices.IndexOf("1000", StringComparison.Ordinal), Is.LessThan(choices.IndexOf("4000", StringComparison.Ordinal)));
        });
        var posted = await GetHtml("/finance/journals/" + postedId);
        Assert.That(posted, Does.Not.Contain("posting-account-options"));
    }

    [Test]
    public async Task Journal_entry_forms_disable_autocomplete_and_explicitly_discourage_1password()
    {
        var html = await GetHtml("/finance/journals/" + draftId);
        var forms = Regex.Matches(html, """<form\b[^>]*>""");
        foreach (Match form in forms)
            Assert.That(form.Value, Does.Contain("autocomplete=\"off\""));
        foreach (var name in new[] { "accountNumber", "debit", "credit" })
        {
            var input = Regex.Match(html, "<input(?=[^>]*name=\"" + name + "\")[^>]*>").Value;
            Assert.That(input, Does.Contain("autocomplete=\"off\"").And.Contain("data-1p-ignore=\"true\""), name);
        }
        var journalForms = forms.Cast<Match>().Where(m => m.Value.Contains("/finance/journals/", StringComparison.Ordinal)).ToArray();
        Assert.That(journalForms.Length, Is.EqualTo(4), "Append, post, durable validation and cancellation.");
        foreach (var form in journalForms)
            Assert.That(form.Value, Does.Contain("data-1p-ignore=\"true\""));
        Assert.That(html, Does.Contain("list=\"posting-account-options\""));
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

    [Test]
    public async Task Trial_balance_groups_all_accounts_with_visible_subtotals_and_report_totals()
    {
        var html = await GetHtml("/finance/trial-balance?AsOf=2026-01-31");
        var folders = Regex.Matches(html, """<details class="account-folder trial-balance-folder" open>.*?</details>""", RegexOptions.Singleline);
        Assert.That(folders.Count, Is.EqualTo(3));
        Assert.Multiple(() =>
        {
            Assert.That(folders[0].Value, Does.Contain("<span>Asset</span>").And.Contain("Cash &lt;reserve&gt;"));
            Assert.That(folders[0].Value, Does.Contain("/finance/accounts/" + cashId));
            Assert.That(folders[0].Value, Does.Contain("From=2026-01-01").And.Contain("To=2026-01-31"));
            Assert.That(folders[1].Value, Does.Contain("<span>Revenue</span>"));
            Assert.That(folders[2].Value, Does.Contain("<span>Expense</span>").And.Contain("Inactive account").And.Contain("Pagination account 50"));
            Assert.That(folders[2].Value.IndexOf(">9999</a>", StringComparison.Ordinal), Is.LessThan(folders[2].Value.IndexOf(">Z000</a>", StringComparison.Ordinal)));
        });
        var summaries = folders.Cast<Match>()
            .Select(folder => Regex.Match(folder.Value, "<summary>.*?</summary>", RegexOptions.Singleline).Value).ToArray();
        Assert.Multiple(() =>
        {
            Assert.That(summaries[0], Does.Contain("Debit balance: 125.50").And.Contain("Credit balance: 0.00"));
            Assert.That(summaries[1], Does.Contain("Debit balance: 0.00").And.Contain("Credit balance: 125.50"));
            Assert.That(summaries[2], Does.Contain("52 accounts").And.Contain("Debit balance: 0.00").And.Contain("Credit balance: 0.00"));
        });
        var outsideFolders = Regex.Replace(html, """<details class="account-folder trial-balance-folder" open>.*?</details>""", "", RegexOptions.Singleline);
        Assert.Multiple(() =>
        {
            Assert.That(outsideFolders, Does.Contain("<dt>Total debit balance</dt><dd>125.50</dd>"));
            Assert.That(outsideFolders, Does.Contain("<dt>Total credit balance</dt><dd>125.50</dd>"));
            Assert.That(outsideFolders, Does.Contain("Difference: 0.00"));
        });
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
