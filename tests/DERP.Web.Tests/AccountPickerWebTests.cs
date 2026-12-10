using System.Net;
using System.Text.RegularExpressions;
using DERP.Configuration;
using DERP.GL;
using DERP.Migrations;
using DERP.OrderToCash;
using DERP.ProcureToPay;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DERP.Web.Tests;

public sealed partial class WebWriteTests
{
    [TestCase("/settings/sales-posting", "Revenue", "Sales:Accounts:Revenue", AccountType.Revenue)]
    [TestCase("/settings/purchase-invoices", "FreightExpense", "Purchasing:Accounts:FreightExpense", AccountType.Expense)]
    public async Task Posting_picker_creates_active_audited_accounts_and_mappings_together(
        string path, string role, string key, AccountType type)
    {
        var (freight, tax) = await PurchaseExpenseChoices();
        var html = await Get(path);
        var number = "NEW-" + Guid.NewGuid().ToString("N")[..8];
        var form = path == SalesPostingPath ? SalesPostingForm(html) : new Dictionary<string, string>
        {
            ["Input.ExpectedVersion"] = Hidden(html, "Input.ExpectedVersion"),
            ["Input.FreightExpense"] = freight, ["Input.PurchaseTaxExpense"] = tax
        };
        form["Input." + role] = "";
        form["Create[" + role + "].Mode"] = "create";
        form["Create[" + role + "].Number"] = number;
        form["Create[" + role + "].Name"] = "New <posting> account";
        // The role owns the type; an injected form value cannot override it.
        form["Create[" + role + "].Type"] = "Asset";
        using (var noCsrf = await client.PostAsync(path, new FormUrlEncodedContent(form)))
            Assert.That(noCsrf.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        using (var saved = await Post(path, form)) await AssertRedirect(saved);
        await using var gl = new GlDbContext(ModuleContexts.Options<GlDbContext>("gl", connectionString));
        var account = await gl.Accounts.SingleAsync(a => a.Number == number);
        Assert.Multiple(() =>
        {
            Assert.That(account.Type, Is.EqualTo(type));
            Assert.That(account.IsActive, Is.True);
            Assert.That(account.CreatedBy, Is.EqualTo(FixtureAuthentication.ActorId));
        });
        await using var configuration = EmailConfiguration();
        var mapping = await configuration.ConfigurationEntries.SingleAsync(e => e.Key == key && e.EnvironmentName == "Development");
        Assert.That(mapping.Value, Is.EqualTo(number));
        Assert.That(mapping.ModifiedBy ?? mapping.CreatedBy, Is.EqualTo(FixtureAuthentication.ActorId));
        Assert.That(await Get(path), Does.Contain("New &lt;posting&gt; account"));
        using var stale = await Post(path, form);
        Assert.That(stale.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        Assert.That(await gl.Accounts.CountAsync(a => a.Number == number), Is.EqualTo(1));
    }

    [TestCase("/settings/sales-posting", "Revenue")]
    [TestCase("/settings/purchase-invoices", "FreightExpense")]
    public async Task Invalid_sibling_mapping_rolls_back_new_account_and_retains_creation_fields(string path, string role)
    {
        var html = await Get(path);
        var number = "FAIL-" + Guid.NewGuid().ToString("N")[..8];
        var form = path == SalesPostingPath ? SalesPostingForm(html, cash: "MISSING") : new Dictionary<string, string>
        {
            ["Input.ExpectedVersion"] = Hidden(html, "Input.ExpectedVersion"),
            ["Input.FreightExpense"] = "", ["Input.PurchaseTaxExpense"] = "MISSING"
        };
        form["Create[" + role + "].Mode"] = "create";
        form["Create[" + role + "].Number"] = number;
        form["Create[" + role + "].Name"] = "Retained account";
        using var response = await Post(path, form);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var returned = await response.Content.ReadAsStringAsync();
        Assert.That(returned, Does.Contain("validation-summary-errors").And.Contain(number).And.Contain("Retained account"));
        Assert.That(returned, Does.Contain("value=\"create\" selected=\"selected\""));
        await using var gl = new GlDbContext(ModuleContexts.Options<GlDbContext>("gl", connectionString));
        Assert.That(await gl.Accounts.AnyAsync(a => a.Number == number), Is.False);
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task Duplicate_account_creation_does_not_change_settings(bool sales)
    {
        var path = sales ? SalesPostingPath : "/settings/purchase-invoices";
        var (freight, tax) = await PurchaseExpenseChoices();
        var html = await Get(path);
        var role = sales ? "Revenue" : "FreightExpense";
        var form = sales ? SalesPostingForm(html) : new Dictionary<string, string>
        {
            ["Input.ExpectedVersion"] = Hidden(html, "Input.ExpectedVersion"),
            ["Input.FreightExpense"] = freight, ["Input.PurchaseTaxExpense"] = tax
        };
        form["Create[" + role + "].Mode"] = "create";
        form["Create[" + role + "].Number"] = sales ? "4000" : freight;
        form["Create[" + role + "].Name"] = "Duplicate account";
        await using var configuration = EmailConfiguration();
        var before = await configuration.ConfigurationEntries.AsNoTracking().OrderBy(e => e.Id)
            .Select(e => new { e.Id, e.Version, e.Value }).ToArrayAsync();
        using var response = await Post(path, form);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await response.Content.ReadAsStringAsync(), Does.Contain("validation-summary-errors"));
        var after = await configuration.ConfigurationEntries.AsNoTracking().OrderBy(e => e.Id)
            .Select(e => new { e.Id, e.Version, e.Value }).ToArrayAsync();
        Assert.That(after, Is.EqualTo(before));
        await using var gl = new GlDbContext(ModuleContexts.Options<GlDbContext>("gl", connectionString));
        Assert.That(await gl.Accounts.CountAsync(a => a.Number == form["Create[" + role + "].Number"]), Is.EqualTo(1));
    }

    [TestCase("select")]
    [TestCase("invalid")]
    public async Task Select_mode_ignores_blank_creation_fields_and_invalid_mode_is_rejected(string mode)
    {
        var html = await Get(SalesPostingPath);
        var form = SalesPostingForm(html);
        form["Create[Revenue].Mode"] = mode;
        form["Create[Revenue].Number"] = "";
        form["Create[Revenue].Name"] = "";
        using var response = await Post(SalesPostingPath, form);
        Assert.That(response.StatusCode, Is.EqualTo(mode == "select" ? HttpStatusCode.Redirect : HttpStatusCode.OK));
        if (mode == "invalid")
            Assert.That(await response.Content.ReadAsStringAsync(), Does.Contain("Choose select existing or create new."));
    }

    [TestCase("/settings/sales-posting", 5)]
    [TestCase("/settings/purchase-invoices", 2)]
    public async Task Account_pickers_render_type_ranges_then_number_and_name_with_no_nested_forms(string path, int count)
    {
        var html = await Get(path);
        var pickers = Regex.Matches(html, """<fieldset class="account-picker".*?</fieldset>""", RegexOptions.Singleline);
        Assert.That(pickers.Count, Is.EqualTo(count));
        foreach (Match picker in pickers)
        {
            Assert.That(picker.Value, Does.Contain("Select existing").And.Contain("Create new"));
            Assert.That(picker.Value.IndexOf("</select>", StringComparison.Ordinal), Is.LessThan(picker.Value.IndexOf("Type:", StringComparison.Ordinal)));
            Assert.That(picker.Value.IndexOf("Type:", StringComparison.Ordinal), Is.LessThan(picker.Value.IndexOf("Common numbers:", StringComparison.Ordinal)));
            Assert.That(picker.Value.IndexOf(">Number</label>", StringComparison.Ordinal), Is.LessThan(picker.Value.IndexOf(">Name</label>", StringComparison.Ordinal)));
            Assert.That(picker.Value, Does.Not.Contain("<form"));
        }
    }

    [Test]
    public async Task New_account_renders_type_first_and_does_not_enforce_suggested_ranges()
    {
        var html = await Get("/finance/accounts/new");
        Assert.That(html.IndexOf("name=\"Input.Type\"", StringComparison.Ordinal), Is.LessThan(html.IndexOf("name=\"Input.Number\"", StringComparison.Ordinal)));
        Assert.That(html.IndexOf("name=\"Input.Number\"", StringComparison.Ordinal), Is.LessThan(html.IndexOf("name=\"Input.Name\"", StringComparison.Ordinal)));
        Assert.That(WebUtility.HtmlDecode(html), Does.Contain("1000–1999").And.Contain("5000–5999").And.Contain("6000–6999"));
        var path = await Create("/finance/accounts/new", new()
        {
            ["Input.Type"] = "4", ["Input.Number"] = "CUSTOM-" + Guid.NewGuid().ToString("N")[..8],
            ["Input.Name"] = "Custom expense", ["Input.IsActive"] = "true"
        });
        var edit = await Get(path + "/edit");
        var ids = Regex.Matches(edit, "\\bid=\"([^\"]+)\"").Select(m => m.Groups[1].Value).ToArray();
        Assert.That(ids.Distinct().Count(), Is.EqualTo(ids.Length));
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task Creating_posting_accounts_requires_explicit_permission(bool sales)
    {
        await using var source = NpgsqlDataSource.Create(connectionString);
        var denied = new PostingAccess("CreateAccount");
        var number = "DENY-" + Guid.NewGuid().ToString("N")[..8];
        if (sales)
        {
            var service = new SalesPostingSettingsOperations(source, TimeProvider.System, new PostingActor(), denied);
            var snapshot = await service.Read("Development");
            Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.Save("Development",
                new(snapshot.Version, "1100", "4000", "1000", "", "",
                    new Dictionary<string, AccountCreation> { ["Sales:Accounts:Revenue"] = new(number, "Denied") })));
        }
        else
        {
            var service = new PurchaseInvoiceChargesSettingsOperations(source, TimeProvider.System, new PostingActor(), denied);
            var snapshot = await service.Read("Development");
            Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.Save("Development",
                new(snapshot.Version, "", "", new Dictionary<string, AccountCreation>
                    { ["Purchasing:Accounts:FreightExpense"] = new(number, "Denied") })));
        }
        await using var gl = new GlDbContext(ModuleContexts.Options<GlDbContext>("gl", connectionString));
        Assert.That(await gl.Accounts.AnyAsync(a => a.Number == number), Is.False);
    }
}
