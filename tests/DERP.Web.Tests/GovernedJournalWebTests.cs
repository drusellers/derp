using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DERP.EventManagement;
using DERP.GL;
using DERP.Migrations;
using Microsoft.EntityFrameworkCore;

namespace DERP.Web.Tests;

public sealed partial class WebWriteTests
{
    [Test]
    public async Task Manual_journal_validation_posting_and_reversal_share_UI_API_commands_and_safe_replay()
    {
        var path = await Create("/finance/journals/new", new() { ["Input.Description"] = "Governed funding", ["Input.Date"] = "2026-01-15" });
        var id = Guid.Parse(path.Split('/').Last());
        await Append(path, "1000", "100", "0"); await Append(path, "4000", "0", "100");
        var html = await Get(path);
        using (var validated = await Post(path + "?handler=Validate", new()
        {
            ["version"] = Hidden(html, "version"), ["commandId"] = Guid.NewGuid().ToString()
        })) await AssertRedirect(validated);
        html = await Get(path);
        Assert.That(html, Does.Contain("Validated").And.Contain("ValidateJournal"));
        Assert.That(await FindWork("accounting", "journals", id), Is.Not.Null, "Validated journals remain unposted work.");
        using (var denied = await client.PostAsJsonAsync($"/api/fms/gl/journals/{id}/post", new { commandId = Guid.NewGuid(), expectedVersion = Guid.Parse(Hidden(html, "version")) }))
            Assert.That(denied.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        using (var csrf = await client.GetFromJsonAsync<JsonDocument>("/api/antiforgery"))
            client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", csrf!.RootElement.GetProperty("data").GetProperty("requestToken").GetString());
        var posting = new { commandId = Guid.NewGuid(), expectedVersion = Guid.Parse(Hidden(html, "version")) };
        using (var posted = await client.PostAsJsonAsync($"/api/fms/gl/journals/{id}/post", posting))
            Assert.That(posted.StatusCode, Is.EqualTo(HttpStatusCode.OK), await posted.Content.ReadAsStringAsync());
        html = await Get(path);
        Assert.That(html, Does.Not.Contain("Append posting").And.Contain("Reverse manual journal"));
        Assert.That(await FindWork("accounting", "journals", id), Is.Null);
        var reversalId = Guid.NewGuid();
        var reversal = new { commandId = Guid.NewGuid(), expectedVersion = Guid.Parse(Hidden(html, "version")),
            reversalJournalId = reversalId, accountingDate = "2026-01-16", reason = "Correct manual funding" };
        for (var attempt = 0; attempt < 2; attempt++)
        {
            using var reversed = await client.PostAsJsonAsync($"/api/fms/gl/journals/{id}/reverse", reversal);
            Assert.That(reversed.StatusCode, Is.EqualTo(HttpStatusCode.OK), await reversed.Content.ReadAsStringAsync());
        }
        html = await Get(path); Assert.That(html, Does.Contain("Reversed").And.Contain($"/finance/journals/{reversalId}"));
        Assert.That(html, Does.Not.Contain("Reverse manual journal"));
        var compensating = await Get($"/finance/journals/{reversalId}");
        Assert.That(compensating, Does.Contain("original journal").And.Contain($"/finance/journals/{id}"));
        using (var replay = await client.PostAsJsonAsync($"/api/fms/gl/journals/{id}/post", posting))
            Assert.That(replay.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using (var history = await client.GetFromJsonAsync<JsonDocument>($"/api/fms/gl/journals/{id}/history"))
            Assert.That(history!.RootElement.GetProperty("data").GetArrayLength(), Is.EqualTo(6));
        using (var unknown = await client.GetAsync($"/api/fms/gl/journals/{Guid.NewGuid()}"))
            Assert.That(unknown.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        await using var db = new GlDbContext(ModuleContexts.Options<GlDbContext>("gl", connectionString));
        Assert.That(await db.JournalEntries.CountAsync(j => j.Status == JournalEntryStatus.Posted), Is.EqualTo(2));
        await using var events = new EventDbContext(ModuleContexts.Options<EventDbContext>("events", connectionString));
        Assert.That(await events.Events.CountAsync(e => e.Type == JournalEvents.Posted || e.Type == JournalEvents.Reversed), Is.EqualTo(3));
    }

    [Test]
    public async Task Cancellation_retains_unposted_UI_history_and_API_requires_command_and_version()
    {
        var path = await Create("/finance/journals/new", new() { ["Input.Description"] = "Cancel this draft", ["Input.Date"] = "2026-01-15" });
        var html = await Get(path);
        using (var cancelled = await Post(path + "?handler=Cancel", new()
        {
            ["version"] = Hidden(html, "version"), ["commandId"] = Guid.NewGuid().ToString(), ["reason"] = "Not required"
        })) await AssertRedirect(cancelled);
        html = await Get(path); Assert.That(html, Does.Contain("Cancelled").And.Not.Contain("Append posting").And.Not.Contain("Reverse manual journal"));
        using (var csrf = await client.GetFromJsonAsync<JsonDocument>("/api/antiforgery"))
            client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", csrf!.RootElement.GetProperty("data").GetProperty("requestToken").GetString());
        using var invalid = await client.PostAsJsonAsync($"/api/fms/gl/journals/{path.Split('/').Last()}/post", new { commandId = Guid.Empty, expectedVersion = Guid.Empty });
        Assert.That(invalid.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }
}
