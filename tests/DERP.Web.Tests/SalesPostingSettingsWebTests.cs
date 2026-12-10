using System.Net;
using DERP.Abstractions;
using DERP.Configuration;
using DERP.OrderToCash;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DERP.Web.Tests;

public sealed partial class WebWriteTests
{
    private const string SalesPostingPath = "/settings/sales-posting";
    private static Dictionary<string, string> SalesPostingForm(string html, string ar = "1100", string revenue = "4000", string cash = "1000") => new()
    {
        ["Input.ExpectedVersion"] = Hidden(html, "Input.ExpectedVersion"),
        ["Input.Receivables"] = ar, ["Input.Revenue"] = revenue, ["Input.Cash"] = cash,
        ["Input.ShippingRevenue"] = "", ["Input.TaxPayable"] = ""
    };

    [Test]
    public async Task Sales_posting_settings_save_scoped_audited_accounts_with_csrf_and_stale_form_protection()
    {
        await using var db = EmailConfiguration();
        var store = new DerpConfigurationStore(db);
        await store.SetManyAsync([
            new("Sales:Accounts:Receivables", "1100", "Development", "text/plain", "Keep AR description"),
            new("Sales:Accounts:Revenue", "", "Development"),
            new("Unrelated:SalesPostingTest", "keep", "Development")
        ]);
        var html = await Get(SalesPostingPath);
        Assert.That(html, Does.Contain("Currently loaded account").IgnoreCase.And.Contain("Development").And.Contain("Input.Cash"));
        Assert.That(await Get("/settings"), Does.Contain("href=\"/settings/sales-posting\""));
        using (var noCsrf = await client.PostAsync(SalesPostingPath, new FormUrlEncodedContent(SalesPostingForm(html))))
            Assert.That(noCsrf.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        using (var saved = await Post(SalesPostingPath, SalesPostingForm(html))) await AssertRedirect(saved);
        var savedRows = await db.ConfigurationEntries.AsNoTracking().Where(e => e.EnvironmentName == "Development").ToListAsync();
        Assert.That(savedRows.Single(e => e.Key == "Sales:Accounts:Receivables").Description, Is.EqualTo("Keep AR description"));
        var revenue = savedRows.Single(e => e.Key == "Sales:Accounts:Revenue");
        Assert.That(revenue.Value, Is.EqualTo("4000"));
        Assert.That(revenue.ModifiedBy, Is.EqualTo(FixtureAuthentication.ActorId));
        Assert.That(savedRows.Single(e => e.Key == "Unrelated:SalesPostingTest").Value, Is.EqualTo("keep"));
        using var stale = await Post(SalesPostingPath, SalesPostingForm(html));
        Assert.That(stale.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
    }

    [TestCase("", "4000", "1000")]
    [TestCase("MISSING", "4000", "1000")]
    [TestCase("1100", "1000", "1000")]
    [TestCase("1000", "4000", "1000")]
    public async Task Sales_posting_settings_reject_invalid_roles_without_partial_writes(string ar, string revenue, string cash)
    {
        await using var db = EmailConfiguration();
        var html = await Get(SalesPostingPath);
        var before = await db.ConfigurationEntries.AsNoTracking().Where(e => e.Key.StartsWith("Sales:Accounts:") && e.EnvironmentName == "Development")
            .OrderBy(e => e.Key).Select(e => e.Version).ToArrayAsync();
        using var invalid = await Post(SalesPostingPath, SalesPostingForm(html, ar, revenue, cash));
        Assert.That(invalid.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await invalid.Content.ReadAsStringAsync(), Does.Contain("validation-summary-errors"));
        var after = await db.ConfigurationEntries.AsNoTracking().Where(e => e.Key.StartsWith("Sales:Accounts:") && e.EnvironmentName == "Development")
            .OrderBy(e => e.Key).Select(e => e.Version).ToArrayAsync();
        Assert.That(after, Is.EqualTo(before));
    }

    [Test]
    public async Task Sales_posting_runtime_loads_from_the_environment_selected_database()
    {
        await using var db = EmailConfiguration();
        await new DerpConfigurationStore(db).SetManyAsync([
            new("Sales:Accounts:Receivables", "1100", "Development"),
            new("Sales:Accounts:Revenue", "4000", "Development"),
            new("Sales:Accounts:Cash", "1000", "Development")
        ]);
        var previous = Environment.GetEnvironmentVariable("ConnectionStrings__Derp");
        try
        {
            Environment.SetEnvironmentVariable("ConnectionStrings__Derp", connectionString);
            // No in-memory account overrides: these must come from the selected database.
            await using var selected = new DerpWebApiTests.DerpWebApplicationFactory();
            using var selectedClient = selected.CreateClient();
            var html = await selectedClient.GetStringAsync(SalesPostingPath);
            Assert.That(html, Does.Contain("Currently loaded account"));
            foreach (var account in new[] { "1100", "4000", "1000" })
                Assert.That(html, Does.Match(@"(?s)<td>" + account + @"</td><td>Development</td>\s*<td>\s*<span class=""account-comparison account-comparison--match""[^>]*>.*?</span> " + account));
        }
        finally { Environment.SetEnvironmentVariable("ConnectionStrings__Derp", previous); }
    }

    [TestCase("1100", true)]
    [TestCase("1200", false)]
    [TestCase("", false)]
    public async Task Sales_posting_comparison_shows_matches_or_loaded_to_saved_accounts(string loaded, bool matches)
    {
        await using var db = EmailConfiguration();
        await new DerpConfigurationStore(db).SetManyAsync([
            new("Sales:Accounts:Receivables", "1100", "Development"),
            new("Sales:Accounts:ShippingRevenue", "", "Development")
        ]);
        await using var comparison = new DerpWebApiTests.DerpWebApplicationFactory(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Derp"] = connectionString,
            ["Sales:Accounts:Receivables"] = loaded,
            ["Sales:Accounts:ShippingRevenue"] = ""
        });
        using var comparisonClient = comparison.CreateClient();
        var html = await comparisonClient.GetStringAsync(SalesPostingPath);
        var row = System.Text.RegularExpressions.Regex.Match(html, @"(?s)<tr>\s*<td>Accounts receivable</td>.*?</tr>").Value;
        Assert.That(row, Is.Not.Empty);
        if (matches)
        {
            Assert.That(row, Does.Contain("account-comparison--match").And.Contain("Matches saved account"));
        }
        else
        {
            Assert.That(row, Does.Not.Contain("account-comparison--match"));
            Assert.That(row, Does.Contain("<span>" + (loaded.Length == 0 ? "Not configured" : loaded) + "</span>"));
            Assert.That(row, Does.Contain("differs from saved account").And.Contain("<strong>1100</strong>"));
        }
        // Explicitly cleared optional mappings have the same display as missing mappings.
        var optionalRow = System.Text.RegularExpressions.Regex.Match(html, @"(?s)<tr>\s*<td>Shipping revenue \(optional\)</td>.*?</tr>").Value;
        Assert.That(optionalRow, Does.Contain("account-comparison--match").And.Contain("</span> Not configured"));
    }

    private sealed class PostingActor : ICurrentActor { public string ActorId => "posting-settings-test"; }
    private sealed class PostingAccess(string? deny = null) : IOperationAuthorizer
    {
        public Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken cancellationToken = default) => Task.FromResult(operation != deny);
    }

    [Test]
    public async Task Sales_posting_settings_check_permissions_inheritance_cash_agreement_and_no_op_saves()
    {
        await using var source = NpgsqlDataSource.Create(connectionString);
        var settings = new SalesPostingSettingsOperations(source, TimeProvider.System, new PostingActor(), new PostingAccess());
        var scope = "SalesPosting-" + Guid.NewGuid().ToString("N");
        await using var db = EmailConfiguration();
        var store = new DerpConfigurationStore(db);
        await store.SetManyAsync([new("Sales:Accounts:Receivables", "1100"), new("Sales:Accounts:Cash", "1000"), new("Purchasing:Accounts:Cash", "1000")]);
        var first = await settings.Read(scope);
        Assert.That(first.Values["Sales:Accounts:Receivables"].SourceEnvironment, Is.EqualTo(""));
        var request = new SaveSalesPostingSettings(first.Version, "1100", "4000", "1000", "", "");
        Assert.ThrowsAsync<UnauthorizedAccessException>(() => new SalesPostingSettingsOperations(source, TimeProvider.System, new PostingActor(), new PostingAccess("ReadConfiguration")).Read(scope));
        Assert.ThrowsAsync<UnauthorizedAccessException>(() => new SalesPostingSettingsOperations(source, TimeProvider.System, new PostingActor(), new PostingAccess("WriteConfiguration")).Save(scope, request));
        Assert.ThrowsAsync<ArgumentException>(() => settings.Save(scope, request with { Cash = "1200" }));
        Assert.That(await db.ConfigurationEntries.CountAsync(e => e.EnvironmentName == scope), Is.Zero);
        await store.SetAsync(new("Sales:Accounts:Cash", "1200"));
        Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => settings.Save(scope, request));
        await store.SetAsync(new("Sales:Accounts:Cash", "1000"));
        first = await settings.Read(scope);
        await settings.Save(scope, request with { ExpectedVersion = first.Version });
        var saved = await settings.Read(scope);
        Assert.That(saved.Values["Sales:Accounts:Receivables"].SourceEnvironment, Is.EqualTo(scope));
        await settings.Save(scope, request with { ExpectedVersion = saved.Version });
        Assert.That((await settings.Read(scope)).Version, Is.EqualTo(saved.Version));
    }
}
