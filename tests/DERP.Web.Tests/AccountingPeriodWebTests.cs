using System.Net;
using DERP.GL;
using DERP.Migrations;
using Microsoft.EntityFrameworkCore;

namespace DERP.Web.Tests;

public sealed partial class WebWriteTests
{
    [Test]
    public async Task Accounting_period_forms_setup_warn_close_reject_reopen_and_preserve_audited_history()
    {
        const int year = 2032;
        var index = await Get("/finance/periods?Year=" + year);
        Assert.That(index, Does.Contain("No periods are configured"));
        using (var noToken = await client.PostAsync("/finance/periods", new FormUrlEncodedContent(new Dictionary<string, string>
            { ["Year"] = year.ToString(), ["CommandId"] = Guid.NewGuid().ToString() })))
            Assert.That(noToken.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        using (var created = await Post("/finance/periods", new() { ["Year"] = year.ToString(), ["CommandId"] = Hidden(index, "CommandId") }))
            await AssertRedirect(created);
        index = await Get("/finance/periods?Year=" + year);
        Assert.That(index, Does.Contain("February 2032").And.Contain("2032-02-29"));
        var journal = await Create("/finance/journals/new", new() { ["Input.Description"] = "Period draft", ["Input.Date"] = "2032-01-15" });
        await Append(journal, "1000", "10", "0");
        await Append(journal, "4000", "0", "10");
        await using var db = new GlDbContext(ModuleContexts.Options<GlDbContext>("gl", connectionString));
        var jan = await db.AccountingPeriods.AsNoTracking().SingleAsync(p => p.Year == year && p.Month == 1);
        var path = "/finance/periods/" + jan.Id;
        var detail = await Get(path);
        Assert.That(detail, Does.Contain("1 unposted GL journals").And.Contain(journal));
        Assert.That(detail, Does.Contain("Future").And.Contain("Open period"));
        using (var opened = await Post(path, new() { ["CommandId"] = Hidden(detail, "CommandId"), ["Version"] = Hidden(detail, "Version"), ["Reason"] = "Explicit opening", ["action"] = "open" }))
            await AssertRedirect(opened);
        detail = await Get(path);
        var closeId = Hidden(detail, "CommandId");
        var closeVersion = Hidden(detail, "Version");
        using (var blank = await Post(path, new() { ["CommandId"] = closeId, ["Version"] = closeVersion, ["Reason"] = "", ["action"] = "close" }))
            Assert.That(blank.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using (var close = await Post(path, new() { ["CommandId"] = closeId, ["Version"] = closeVersion, ["Reason"] = "<reviewed>", ["action"] = "close" }))
            await AssertRedirect(close);
        detail = await Get(path);
        Assert.That(detail, Does.Contain("&lt;reviewed&gt;").And.Contain(FixtureAuthentication.ActorId).And.Contain("Reopen period"));
        using (var stale = await Post(path, new() { ["CommandId"] = Guid.NewGuid().ToString(), ["Version"] = closeVersion, ["Reason"] = "Stale tab", ["action"] = "reopen" }))
            Assert.That(stale.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        var journalHtml = await Get(journal);
        Assert.That(journalHtml, Does.Contain("January 2032 is closed"));
        using (var blocked = await Post(journal + "?handler=Post", new() { ["version"] = Hidden(journalHtml, "version") }))
            Assert.That(await blocked.Content.ReadAsStringAsync(), Does.Contain("January 2032 is closed"));
        using (var reopen = await Post(path, new() { ["CommandId"] = Hidden(detail, "CommandId"), ["Version"] = Hidden(detail, "Version"), ["Reason"] = "Late correction", ["action"] = "reopen" }))
            await AssertRedirect(reopen);
        journalHtml = await Get(journal);
        using (var posted = await Post(journal + "?handler=Post", new() { ["version"] = Hidden(journalHtml, "version") }))
            await AssertRedirect(posted);
        Assert.That(await Get(path), Does.Contain("Late correction").And.Contain("ClosePeriod").And.Contain("ReopenPeriod"));
    }
}
