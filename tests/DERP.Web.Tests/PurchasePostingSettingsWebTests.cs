using System.Net;
using DERP.Configuration;
using DERP.GL;
using DERP.Migrations;
using DERP.ProcureToPay;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DERP.Web.Tests;

public sealed partial class WebWriteTests
{
    private const string PurchasePostingPath = "/settings/purchase-posting";
    private static Dictionary<string, string> PurchasePostingForm(string html, string inventory = "1200", string accrual = "2100",
        string ap = "2000", string cash = "1000") => new()
    {
        ["Input.ExpectedVersion"] = Hidden(html, "Input.ExpectedVersion"), ["Input.Inventory"] = inventory,
        ["Input.ReceivedNotInvoiced"] = accrual, ["Input.Payables"] = ap, ["Input.Cash"] = cash
    };

    [Test]
    public async Task Purchasing_posting_settings_preserve_scope_metadata_and_unrelated_values_and_reject_stale_forms()
    {
        await using var db = EmailConfiguration();
        await new DerpConfigurationStore(db).SetManyAsync([
            new("Purchasing:Accounts:Inventory", "1200", "Development", "text/plain", "Keep inventory description"),
            new("Purchasing:Accounts:Payables", "", "Development"),
            new("Unrelated:PurchasePostingTest", "keep", "Development")
        ]);
        var html = await Get(PurchasePostingPath);
        Assert.That(html, Does.Contain("Currently loaded account").And.Contain("Development").And.Contain("Create new"));
        Assert.That(await Get("/settings"), Does.Contain("href=\"/settings/purchase-posting\""));
        using (var noCsrf = await client.PostAsync(PurchasePostingPath, new FormUrlEncodedContent(PurchasePostingForm(html))))
            Assert.That(noCsrf.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        using (var saved = await Post(PurchasePostingPath, PurchasePostingForm(html))) await AssertRedirect(saved);
        var rows = await db.ConfigurationEntries.AsNoTracking().Where(e => e.EnvironmentName == "Development").ToListAsync();
        Assert.That(rows.Single(e => e.Key == "Purchasing:Accounts:Inventory").Description, Is.EqualTo("Keep inventory description"));
        Assert.That(rows.Single(e => e.Key == "Purchasing:Accounts:Payables").Value, Is.EqualTo("2000"));
        Assert.That(rows.Single(e => e.Key == "Purchasing:Accounts:Payables").ModifiedBy, Is.EqualTo(FixtureAuthentication.ActorId));
        Assert.That(rows.Single(e => e.Key == "Unrelated:PurchasePostingTest").Value, Is.EqualTo("keep"));
        using var stale = await Post(PurchasePostingPath, PurchasePostingForm(html));
        Assert.That(stale.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
    }

    [TestCase("", "2100", "2000", "1000")]
    [TestCase("MISSING", "2100", "2000", "1000")]
    [TestCase("1200", "1200", "2000", "1000")]
    [TestCase("1200", "2100", "2100", "1000")]
    public async Task Purchasing_invalid_roles_do_not_partially_save(string inventory, string accrual, string ap, string cash)
    {
        await using var db = EmailConfiguration();
        var html = await Get(PurchasePostingPath);
        var before = await db.ConfigurationEntries.AsNoTracking().Where(e => e.Key.StartsWith("Purchasing:Accounts:") && e.EnvironmentName == "Development")
            .OrderBy(e => e.Key).Select(e => e.Version).ToArrayAsync();
        using var response = await Post(PurchasePostingPath, PurchasePostingForm(html, inventory, accrual, ap, cash));
        Assert.That(await response.Content.ReadAsStringAsync(), Does.Contain("validation-summary-errors"));
        var after = await db.ConfigurationEntries.AsNoTracking().Where(e => e.Key.StartsWith("Purchasing:Accounts:") && e.EnvironmentName == "Development")
            .OrderBy(e => e.Key).Select(e => e.Version).ToArrayAsync();
        Assert.That(after, Is.EqualTo(before));
    }

    [Test]
    public async Task Purchasing_settings_authorize_reads_writes_account_creation_and_preserve_no_op_versions()
    {
        await using var source = NpgsqlDataSource.Create(connectionString);
        var settings = new PurchasePostingSettingsOperations(source, TimeProvider.System, new PostingActor(), new PostingAccess());
        var scope = "Purchasing-" + Guid.NewGuid().ToString("N");
        await using var db = EmailConfiguration();
        var store = new DerpConfigurationStore(db);
        await store.SetManyAsync([new("Purchasing:Accounts:Inventory", "1200"), new("Sales:Accounts:Cash", "1000")]);
        var first = await settings.Read(scope);
        Assert.That(first.Values["Purchasing:Accounts:Inventory"].SourceEnvironment, Is.EqualTo(""));
        var request = new SavePurchasePostingSettings(first.Version, "1200", "2100", "2000", "1000");
        Assert.ThrowsAsync<UnauthorizedAccessException>(() => new PurchasePostingSettingsOperations(source, TimeProvider.System, new PostingActor(), new PostingAccess("ReadConfiguration")).Read(scope));
        Assert.ThrowsAsync<UnauthorizedAccessException>(() => new PurchasePostingSettingsOperations(source, TimeProvider.System, new PostingActor(), new PostingAccess("WriteConfiguration")).Save(scope, request));
        Assert.ThrowsAsync<ArgumentException>(() => settings.Save(scope, request with { Cash = "1100" }));
        var number = "NEW-" + Guid.NewGuid().ToString("N")[..8];
        var create = request with { AccountsToCreate = new Dictionary<string, AccountCreation> { ["Purchasing:Accounts:Cash"] = new(number, "New cash") } };
        Assert.ThrowsAsync<UnauthorizedAccessException>(() => new PurchasePostingSettingsOperations(source, TimeProvider.System, new PostingActor(), new PostingAccess("CreateAccount")).Save(scope, create));
        Assert.ThrowsAsync<ArgumentException>(() => settings.Save(scope, create)); // Shared cash mismatch rolls creation back.
        await using var gl = new GlDbContext(ModuleContexts.Options<GlDbContext>("gl", connectionString));
        Assert.That(await gl.Accounts.AnyAsync(a => a.Number == number), Is.False);
        Assert.That(await db.ConfigurationEntries.AnyAsync(e => e.EnvironmentName == scope), Is.False);
        await settings.Save(scope, request);
        var saved = await settings.Read(scope);
        await settings.Save(scope, request with { ExpectedVersion = saved.Version });
        Assert.That((await settings.Read(scope)).Version, Is.EqualTo(saved.Version));
        await store.SetAsync(new("Sales:Accounts:Cash", "1100"));
        Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => settings.Save(scope, request with { ExpectedVersion = saved.Version }));
        await store.SetAsync(new("Sales:Accounts:Cash", "1000"));
    }

    [Test]
    public async Task Purchasing_settings_reject_inactive_accounts_and_posted_control_changes()
    {
        await using var source = NpgsqlDataSource.Create(connectionString);
        var settings = new PurchasePostingSettingsOperations(source, TimeProvider.System, new PostingActor(), new PostingAccess());
        var scope = "Controls-" + Guid.NewGuid().ToString("N");
        await using var gl = new GlDbContext(ModuleContexts.Options<GlDbContext>("gl", connectionString));
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var old = new Account("OLD-" + suffix, "Retained inventory", AccountType.Asset);
        var inactive = new Account("OFF-" + suffix, "Inactive inventory", AccountType.Asset);
        inactive.Deactivate();
        gl.AddRange(old, inactive);
        await gl.SaveChangesAsync();
        await using var config = EmailConfiguration();
        await new DerpConfigurationStore(config).SetAsync(new("Purchasing:Accounts:Inventory", old.Number, scope));
        var cash = await gl.Accounts.Where(a => a.Number == "1000").Select(a => a.Id).SingleAsync();
        var journal = new JournalEntry(new DateOnly(2026, 1, 15), "Control protection test");
        journal.AddPosting(old.Id, 1, 0);
        journal.AddPosting(cash, 0, 1);
        journal.Post(DateTimeOffset.UtcNow, "test");
        gl.Add(journal);
        await gl.SaveChangesAsync();
        var snapshot = await settings.Read(scope);
        var request = new SavePurchasePostingSettings(snapshot.Version, "1200", "2100", "2000", "1000");
        var blocked = Assert.ThrowsAsync<ArgumentException>(() => settings.Save(scope, request));
        Assert.That(blocked!.Message, Does.Contain("posted activity"));
        blocked = Assert.ThrowsAsync<ArgumentException>(() => settings.Save(scope, request with { Inventory = inactive.Number }));
        Assert.That(blocked!.Message, Does.Contain("active Asset"));
        Assert.That((await settings.Read(scope)).Values["Purchasing:Accounts:Inventory"].Value, Is.EqualTo(old.Number));
    }
}
