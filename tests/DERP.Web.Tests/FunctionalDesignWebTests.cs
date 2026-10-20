using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DERP.FunctionalDesign;
using DERP.GL;
using DERP.Migrations;

namespace DERP.Web.Tests;

public sealed partial class WebWriteTests
{
    [Test]
    public async Task Email_interview_UI_saves_text_and_applies_only_after_review_without_creating_files()
    {
        var path = await Create("/functional-design", new()
        {
            ["CommandId"] = Guid.NewGuid().ToString(), ["SessionId"] = Guid.NewGuid().ToString(), ["Name"] = "Email setup",
            ["DefinitionId"] = "email-sending", ["DefinitionVersion"] = "1",
        });
        var directory = Path.Combine(Path.GetTempPath(), "derp-web-email-" + Guid.NewGuid().ToString("N"));
        foreach (var (question, value) in new[] { ("email-provider", "filesystem"), ("email-directory", directory) })
        {
            var html = await Get(path);
            Assert.That(html, Does.Contain("How do you send email?"));
            using var saved = await Post(path + "?handler=Answer", new()
            {
                ["Input.CommandId"] = Guid.NewGuid().ToString(), ["Input.Version"] = Hidden(html, "Input.Version"),
                ["Input.QuestionId"] = question, ["Input.Value"] = value,
            });
            await AssertRedirect(saved);
        }
        using var planResponse = await client.GetFromJsonAsync<JsonDocument>($"/api/functional-design/sessions/{path.Split('/').Last()}/plan");
        var plan = planResponse!.RootElement.GetProperty("data");
        Assert.That(plan.GetProperty("canApply").GetBoolean(), Is.True);
        using (var applied = await Post(path + "?handler=Apply", new()
        {
            ["ApplyCommandId"] = Guid.NewGuid().ToString(),
            ["ExpectedVersion"] = plan.GetProperty("sessionVersion").GetString()!,
            ["PlanFingerprint"] = plan.GetProperty("fingerprint").GetString()!,
        })) await AssertRedirect(applied);
        Assert.That(await Get(path), Does.Contain("DatabaseConfigured"));
        Assert.That(Directory.Exists(directory), Is.False);
    }

    [Test]
    public async Task Functional_design_UI_and_API_keep_answers_draft_until_reviewed_atomic_application()
    {
        await using (var db = new GlDbContext(ModuleContexts.Options<GlDbContext>("gl", connectionString)))
        { db.Add(new Account("2220", "FDD tax payable", AccountType.Liability)); await db.SaveChangesAsync(); }
        var path = await Create("/functional-design", new()
        {
            ["CommandId"] = Guid.NewGuid().ToString(), ["SessionId"] = Guid.NewGuid().ToString(), ["Name"] = "Web implementation",
            ["DefinitionId"] = "sales-tax-and-posting", ["DefinitionVersion"] = "1",
        });
        var html = await Get(path);
        Assert.That(html, Does.Contain("review configuration").IgnoreCase.Or.Contain("Review current configuration"));
        Assert.That(html, Does.Contain("chart-loaded"));
        using (var saved = await Post(path + "?handler=Answer", new()
        {
            ["Input.CommandId"] = Guid.NewGuid().ToString(), ["Input.Version"] = Hidden(html, "Input.Version"),
            ["Input.QuestionId"] = "intended-use", ["Input.Choices"] = "sandbox",
        })) await AssertRedirect(saved);
        var id = Guid.Parse(path.Split('/').Last()); var api = $"/api/functional-design/sessions/{id}";
        using (var denied = await client.PostAsJsonAsync(api + "/answers", new { commandId = Guid.NewGuid() }))
            Assert.That(denied.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        using (var token = await client.GetFromJsonAsync<JsonDocument>("/api/antiforgery"))
            client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", token!.RootElement.GetProperty("data").GetProperty("requestToken").GetString());
        try
        {
            using var detail = await client.GetFromJsonAsync<JsonDocument>(api);
            var version = detail!.RootElement.GetProperty("data").GetProperty("session").GetProperty("version").GetGuid();
            DesignAnswer A(string question, object value) => new(question, JsonSerializer.SerializeToElement(value));
            using (var saved = await client.PostAsJsonAsync(api + "/answers", new SaveDesignAnswers(Guid.NewGuid(), version,
            [
                A("chart-loaded", true), A("receivables-account", "1100"), A("revenue-account", "4000"), A("cash-account", "1000"),
                A("manual-shipping", false), A("tax-provider", "stub"), A("stub-rates", new[] { new { jurisdiction = "TEST", taxType = "sales", rate = .05m } }),
                A("shipping-taxable", true), A("tax-payable-account", "2220")
            ]))) Assert.That(saved.StatusCode, Is.EqualTo(HttpStatusCode.OK), await saved.Content.ReadAsStringAsync());
            using (var markdown = await client.GetAsync(api + "/markdown"))
            {
                Assert.That(markdown.Content.Headers.ContentType!.MediaType, Is.EqualTo("text/markdown"));
                Assert.That(await markdown.Content.ReadAsStringAsync(), Does.Contain("fdd-answer"));
            }
            using (var invalid = await client.PostAsJsonAsync(api + "/import", new ImportDesignAnswers(Guid.NewGuid(), "```fdd-response\n{bad json}\n```")))
                Assert.That(invalid.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            using var planResponse = await client.GetFromJsonAsync<JsonDocument>(api + "/plan");
            var plan = planResponse!.RootElement.GetProperty("data");
            Assert.That(plan.GetProperty("canApply").GetBoolean(), Is.True);
            var command = Guid.NewGuid(); var fingerprint = plan.GetProperty("fingerprint").GetString()!;
            var expected = plan.GetProperty("sessionVersion").GetGuid();
            using (var applied = await Post(path + "?handler=Apply", new()
            { ["ApplyCommandId"] = command.ToString(), ["ExpectedVersion"] = expected.ToString(), ["PlanFingerprint"] = fingerprint })) await AssertRedirect(applied);
            using (var retry = await client.PostAsJsonAsync(api + "/apply", new ApplyDesign(command, expected, fingerprint)))
                Assert.That(retry.StatusCode, Is.EqualTo(HttpStatusCode.OK), await retry.Content.ReadAsStringAsync());
            Assert.That(await Get(path), Does.Contain("DatabaseConfigured"));
        }
        finally { client.DefaultRequestHeaders.Remove("X-CSRF-TOKEN"); }
    }
}

public sealed class FunctionalDesignHttpTests
{
    [Test]
    public async Task Definitions_are_discoverable_offline_and_unknown_versions_do_not_fall_back()
    {
        await using var factory = new DerpWebApiTests.DerpWebApplicationFactory(); using var client = factory.CreateClient();
        using var definitions = await client.GetFromJsonAsync<JsonDocument>("/api/functional-design/definitions");
        Assert.That(definitions!.RootElement.GetProperty("data").GetArrayLength(), Is.EqualTo(2));
        using var email = await client.GetFromJsonAsync<JsonDocument>("/api/functional-design/definitions/email-sending/1");
        Assert.That(email!.RootElement.GetProperty("data").GetProperty("markdown").GetString(), Does.Contain("How do you send email?"));
        using var missing = await client.GetAsync("/api/functional-design/definitions/sales-tax-and-posting/99");
        Assert.That(missing.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        using var unsafeRequest = await client.PostAsJsonAsync("/api/functional-design/sessions", new { });
        Assert.That(unsafeRequest.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }
}
