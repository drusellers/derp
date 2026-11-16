using System.Net;
using DERP.GL;
using DERP.Migrations;
using Microsoft.EntityFrameworkCore;

namespace DERP.Web.Tests;

public sealed partial class WebWriteTests
{
    [Test]
    public async Task Journal_dropdown_revalidates_deactivated_accounts_and_preserves_attempted_number()
    {
        var number = "JOURNAL-" + Guid.NewGuid().ToString("N")[..8];
        await using var gl = new GlDbContext(ModuleContexts.Options<GlDbContext>("gl", connectionString));
        var account = new Account(number, "Dropdown test account", AccountType.Asset);
        gl.Add(account);
        await gl.SaveChangesAsync();
        var path = await Create("/finance/journals/new", new()
        {
            ["Input.Description"] = "Dropdown revalidation", ["Input.Date"] = "2026-01-15"
        });
        var html = await Get(path);
        Assert.That(html, Does.Contain(number));
        account.Deactivate();
        await gl.SaveChangesAsync();
        using var rejected = await Post(path + "?handler=Add", new()
        {
            ["version"] = Hidden(html, "version"), ["accountNumber"] = number, ["debit"] = "10", ["credit"] = "0"
        });
        Assert.That(rejected.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var returned = await rejected.Content.ReadAsStringAsync();
        Assert.That(returned, Does.Contain("Select an active account."));
        Assert.That(Hidden(returned, "accountNumber"), Is.EqualTo(number));
        var choices = System.Text.RegularExpressions.Regex.Match(returned,
            """<datalist id="posting-account-options">.*?</datalist>""", System.Text.RegularExpressions.RegexOptions.Singleline).Value;
        Assert.That(choices, Does.Not.Contain(number));
        var journalId = Guid.Parse(path.Split('/').Last());
        Assert.That(await gl.Postings.AnyAsync(p => p.JournalEntryId == journalId), Is.False);
        await Append(path, "1000", "10", "0");
        Assert.That(await gl.Postings.AnyAsync(p => p.JournalEntryId == journalId), Is.True);
    }
}
