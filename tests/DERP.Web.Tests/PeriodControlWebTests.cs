using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DERP.GL;
using DERP.Migrations;
using Microsoft.EntityFrameworkCore;

namespace DERP.Web.Tests;

public sealed partial class WebWriteTests
{
    [Test]
    public async Task Period_controls_API_and_UI_require_explicit_opening_and_honor_terminal_and_adjustment_states()
    {
        using (var csrf = await client.GetFromJsonAsync<JsonDocument>("/api/antiforgery"))
            client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", csrf!.RootElement.GetProperty("data").GetProperty("requestToken").GetString());
        using (var created = await client.PostAsJsonAsync("/api/fms/gl/fiscal-years", new { commandId = Guid.NewGuid(), year = 2035 }))
            Assert.That(created.StatusCode, Is.EqualTo(HttpStatusCode.OK), await created.Content.ReadAsStringAsync());
        using var rows = await client.GetFromJsonAsync<JsonDocument>("/api/fms/gl/periods?year=2035");
        var january = rows!.RootElement.GetProperty("data")[0]; var id = january.GetProperty("id").GetGuid();
        Assert.That(january.GetProperty("status").GetInt32(), Is.EqualTo((int)AccountingPeriodStatus.Future));
        var path = "/finance/periods/" + id;
        Assert.That(await Get(path), Does.Contain("Open period"));
        async Task Change(string action)
        {
            using var detail = await client.GetFromJsonAsync<JsonDocument>("/api/fms/gl/periods/" + id);
            var version = detail!.RootElement.GetProperty("data").GetProperty("period").GetProperty("version").GetGuid();
            using var result = await client.PostAsJsonAsync($"/api/fms/gl/periods/{id}/{action}",
                new { commandId = Guid.NewGuid(), expectedVersion = version, reason = "Reviewed period transition" });
            Assert.That(result.StatusCode, Is.EqualTo(HttpStatusCode.OK), await result.Content.ReadAsStringAsync());
        }
        await Change("open"); await Change("restrict");
        var standard = await Create("/finance/journals/new", new() { ["Input.Description"] = "Ordinary funding", ["Input.Date"] = "2035-01-15" });
        await Append(standard, "1000", "10", "0"); await Append(standard, "4000", "0", "10");
        Assert.That(await Get(standard), Does.Contain("is restricted"));
        var adjustment = await Create("/finance/journals/new", new() { ["Input.Description"] = "Adjustment funding", ["Input.Date"] = "2035-01-15", ["Input.PostingIntent"] = "Adjustment" });
        await Append(adjustment, "1000", "10", "0"); await Append(adjustment, "4000", "0", "10");
        var html = await Get(adjustment);
        using (var posted = await Post(adjustment + "?handler=Post", new() { ["version"] = Hidden(html, "version"), ["commandId"] = Guid.NewGuid().ToString() }))
            await AssertRedirect(posted);
        Assert.That(await Get(adjustment), Does.Contain("Adjustment"));
        await Change("close");
        var closed = await Get(path);
        Assert.That(closed, Does.Contain("Permanently close period").And.Contain("confirmPermanent"));
        using (var unconfirmed = await Post(path, new() { ["CommandId"] = Guid.NewGuid().ToString(), ["Version"] = Hidden(closed, "Version"), ["Reason"] = "Unconfirmed", ["action"] = "permanently-close" }))
            Assert.That(await unconfirmed.Content.ReadAsStringAsync(), Does.Contain("Confirm irreversible"));
        await Change("permanently-close");
        Assert.That(await Get(path), Does.Not.Contain("name=\"action\""));
        using var unknown = await client.GetAsync("/api/fms/gl/periods/" + Guid.NewGuid());
        Assert.That(unknown.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        using var unknownPage = await client.GetAsync("/finance/periods/" + Guid.NewGuid());
        Assert.That(unknownPage.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }
}
