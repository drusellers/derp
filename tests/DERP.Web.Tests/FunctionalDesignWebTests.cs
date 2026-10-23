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
    public async Task Answered_questions_are_read_only_until_editing_and_validation_keeps_the_editor_open()
    {
        var path = await Create("/functional-design", new()
        {
            ["CommandId"] = Guid.NewGuid().ToString(), ["SessionId"] = Guid.NewGuid().ToString(), ["Name"] = "Editable answers",
            ["DefinitionId"] = "email-sending", ["DefinitionVersion"] = "1",
        });
        var html = await Get(path);
        Assert.That(html, Does.Contain("id=\"answer-email-provider\""));
        Assert.That(html, Does.Contain("class=\"status-bar\"").And.Contain("aria-label=\"Interview status\"").And.Contain("<dt>Status</dt>"));
        Assert.That(html, Does.Match(@"<dt>Scope</dt>\s*<dd>\s*Global\s*</dd>"));
        Assert.That(html, Does.Contain("Version 1").And.Not.Contain("v@session.DefinitionVersion"));
        Assert.That(html, Does.Contain("id=\"question-title-email-provider\">How do you send email?</h2>"));
        Assert.That(html, Does.Contain("class=\"interview-info\"").And.Contain("Mapping notes</h3>"));
        Assert.That(html, Does.Not.Contain("**Mapping notes:**"));
        using (var saved = await Post(path + "?handler=Answer", new()
        {
            ["Input.CommandId"] = Guid.NewGuid().ToString(), ["Input.Version"] = Hidden(html, "Input.Version"),
            ["Input.QuestionId"] = "email-provider", ["Input.Value"] = "filesystem",
        })) await AssertRedirect(saved);

        html = await Get(path);
        Assert.That(html, Does.Contain("Saved answer for email-provider").And.Contain("Save .eml files for inspection"));
        Assert.That(html, Does.Contain("<div class=\"interview-answer__value\">Save .eml files for inspection</div>"));
        Assert.That(html, Does.Contain("EditQuestion=email-provider#question-email-provider"));
        Assert.That(html, Does.Not.Contain("id=\"answer-email-provider\""));
        Assert.That(html, Does.Contain("id=\"answer-email-directory\""));

        var editPath = path + "?EditQuestion=email-provider";
        html = await Get(editPath);
        Assert.That(html, Does.Contain("id=\"answer-email-provider\"").And.Contain("Cancel editing"));
        Assert.That(html, Does.Contain("value=\"filesystem\" selected=\"selected\""));
        Assert.That(await Get(path), Does.Not.Contain("id=\"answer-email-provider\""));

        using (var invalid = await Post(path + "?handler=Answer", new()
        {
            ["Input.CommandId"] = Guid.NewGuid().ToString(), ["Input.Version"] = Hidden(html, "Input.Version"),
            ["Input.QuestionId"] = "email-provider", ["Input.Value"] = "unknown-provider",
        }))
        {
            Assert.That(invalid.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(await invalid.Content.ReadAsStringAsync(), Does.Contain("id=\"answer-email-provider\"").And.Contain("Invalid answer"));
        }
        using (var updated = await Post(path + "?handler=Answer", new()
        {
            ["Input.CommandId"] = Guid.NewGuid().ToString(), ["Input.Version"] = Hidden(html, "Input.Version"),
            ["Input.QuestionId"] = "email-provider", ["Input.Value"] = "null",
        })) await AssertRedirect(updated);
        html = await Get(path);
        Assert.That(html, Does.Contain("Do nothing (discard email)").And.Not.Contain("id=\"answer-email-provider\""));

        html = await Get(editPath);
        using (var cleared = await Post(path + "?handler=Answer", new()
        {
            ["Input.CommandId"] = Guid.NewGuid().ToString(), ["Input.Version"] = Hidden(html, "Input.Version"),
            ["Input.QuestionId"] = "email-provider", ["Input.Value"] = "",
        })) await AssertRedirect(cleared);
        Assert.That(await Get(path), Does.Contain("id=\"answer-email-provider\"").And.Not.Contain("Saved answer for email-provider"));
    }

    [Test]
    public async Task Existing_GL_mapping_is_completed_without_saving_an_interview_answer()
    {
        await using var db = EmailConfiguration();
        await new DERP.Configuration.DerpConfigurationStore(db).SetManyAsync([new("Sales:Accounts:Receivables", "1100")]);
        var path = await Create("/functional-design", new()
        {
            ["CommandId"] = Guid.NewGuid().ToString(), ["SessionId"] = Guid.NewGuid().ToString(), ["Name"] = "Existing mapping",
            ["DefinitionId"] = "sales-tax-and-posting", ["DefinitionVersion"] = "1",
        });
        var html = await Get(path);
        var start = html.IndexOf("id=\"question-receivables-account\"", StringComparison.Ordinal);
        var section = html[start..html.IndexOf("</section>", start, StringComparison.Ordinal)];
        Assert.That(section, Does.Contain("Completed").And.Contain("Existing configuration").And.Contain("1100"));
        Assert.That(section, Does.Contain(">Change</a>").And.Not.Contain("id=\"answer-receivables-account\""));
        Assert.That(section, Does.Not.Contain("Saved answer for receivables-account"));
        html = await Get(path + "?EditQuestion=receivables-account");
        Assert.That(html, Does.Contain("value=\"1100\" selected=\"selected\""));
        Assert.That(html, Does.Contain("id=\"answer-receivables-account\""));
    }

    [Test]
    public async Task Gl_reference_dropdown_lists_active_accounts_of_the_required_type_and_preserves_selection()
    {
        await using (var db = new GlDbContext(ModuleContexts.Options<GlDbContext>("gl", connectionString)))
        {
            db.Add(new Account("1197", "Interview asset", AccountType.Asset));
            db.Add(new Account("4197", "Interview revenue", AccountType.Revenue));
            var inactive = new Account("1198", "Inactive interview asset", AccountType.Asset);
            inactive.Deactivate();
            db.Add(inactive);
            await db.SaveChangesAsync();
        }
        var path = await Create("/functional-design", new()
        {
            ["CommandId"] = Guid.NewGuid().ToString(), ["SessionId"] = Guid.NewGuid().ToString(), ["Name"] = "GL selection",
            ["DefinitionId"] = "sales-tax-and-posting", ["DefinitionVersion"] = "1",
        });
        var html = await Get(path + "?EditQuestion=receivables-account");
        var start = html.IndexOf("id=\"answer-receivables-account\"", StringComparison.Ordinal);
        var section = html[start..html.IndexOf("</section>", start, StringComparison.Ordinal)];
        Assert.That(section, Does.Contain("<select name=\"Input.Value\""));
        Assert.That(section, Does.Contain("1197 · Interview asset").And.Not.Contain("4197").And.Not.Contain("1198"));
        Assert.That(section, Does.Contain("href=\"/finance/accounts/new\""));
        using (var saved = await Post(path + "?handler=Answer", new()
        {
            ["Input.CommandId"] = Guid.NewGuid().ToString(), ["Input.Version"] = Hidden(html, "Input.Version"),
            ["Input.QuestionId"] = "receivables-account", ["Input.Value"] = "1197",
        })) await AssertRedirect(saved);
        Assert.That(await Get(path), Does.Contain("Saved answer for receivables-account"));
        Assert.That(await Get(path + "?EditQuestion=receivables-account"), Does.Contain("value=\"1197\" selected=\"selected\""));
    }

    [Test]
    public async Task Multiple_choice_checkboxes_save_and_switch_to_read_only()
    {
        var path = await Create("/functional-design", new()
        {
            ["CommandId"] = Guid.NewGuid().ToString(), ["SessionId"] = Guid.NewGuid().ToString(), ["Name"] = "Multiple choices",
            ["DefinitionId"] = "sales-tax-and-posting", ["DefinitionVersion"] = "1",
        });
        var html = await Get(path);
        Assert.That(html, Does.Contain("type=\"checkbox\" name=\"Input.Choices\" value=\"sandbox\""));
        Assert.That(html, Does.Contain("Select all that apply").And.Not.Contain("<select name=\"Input.Choices\""));
        using (var saved = await Post(path + "?handler=Answer", new()
        {
            ["Input.CommandId"] = Guid.NewGuid().ToString(), ["Input.Version"] = Hidden(html, "Input.Version"),
            ["Input.QuestionId"] = "intended-use", ["Input.Choices"] = "sandbox",
        })) await AssertRedirect(saved);
        html = await Get(path);
        Assert.That(html, Does.Contain("Saved answer for intended-use"));
        Assert.That(html, Does.Contain("<div class=\"interview-answer__value\">Learning / sandbox configuration</div>"));
        Assert.That(html, Does.Not.Contain("id=\"answer-intended-use\""));
        html = await Get(path + "?EditQuestion=intended-use");
        Assert.That(html, Does.Contain("value=\"sandbox\" checked=\"checked\""));
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task Essay_review_status_is_an_accessible_icon_grouped_with_the_rationale(bool reviewed)
    {
        var path = await Create("/functional-design", new()
        {
            ["CommandId"] = Guid.NewGuid().ToString(), ["SessionId"] = Guid.NewGuid().ToString(), ["Name"] = "Review presentation",
            ["DefinitionId"] = "sales-tax-and-posting", ["DefinitionVersion"] = "1",
        });
        var html = await Get(path);
        using (var saved = await Post(path + "?handler=Answer", new()
        {
            ["Input.CommandId"] = Guid.NewGuid().ToString(), ["Input.Version"] = Hidden(html, "Input.Version"),
            ["Input.QuestionId"] = "business-context", ["Input.Value"] = "tshirts",
            ["Input.Reviewed"] = reviewed.ToString(), ["Input.Notes"] = "Confirmed with the team.",
        })) await AssertRedirect(saved);

        html = await Get(path);
        var start = html.IndexOf("<div class=\"interview-answer__review\">", StringComparison.Ordinal);
        Assert.That(start, Is.GreaterThanOrEqualTo(0));
        var end = html.IndexOf("Edit answer</a>", start, StringComparison.Ordinal);
        var review = html[start..end];
        Assert.That(html, Does.Contain("<p class=\"interview-answer__label\">Your answer</p>"));
        Assert.That(review, Does.Contain($"role=\"img\" aria-label=\"{(reviewed ? "Explicitly reviewed decision" : "Not yet reviewed")}\""));
        Assert.That(review, Does.Contain("<p class=\"interview-answer__label\">Review rationale</p>"));
        Assert.That(review, Does.Contain("<p class=\"interview-answer__rationale\">Confirmed with the team.</p>"));
        Assert.That(review, Does.Not.Contain("<p>Explicitly reviewed decision</p>").And.Not.Contain("<p>Not yet reviewed</p>"));
    }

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
        Assert.That(await Get(path), Does.Contain("Configuration applied"));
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
            Assert.That(await Get(path), Does.Contain("Configuration applied"));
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
        Assert.That(definitions!.RootElement.GetProperty("data").GetArrayLength(), Is.EqualTo(DERP.FunctionalDesign.DesignCatalog.All.Count));
        using var supplier = await client.GetFromJsonAsync<JsonDocument>("/api/functional-design/definitions/purchase-supplier-pricing/1");
        Assert.That(supplier!.RootElement.GetProperty("data").GetProperty("markdown").GetString(), Does.Contain("DEMO-<item number>"));
        using var pricing = await client.GetFromJsonAsync<JsonDocument>("/api/functional-design/definitions/sales-line-pricing/2");
        Assert.That(pricing!.RootElement.GetProperty("data").GetProperty("markdown").GetString(), Does.Contain("an explicit zero is a free line"));
        using var email = await client.GetFromJsonAsync<JsonDocument>("/api/functional-design/definitions/email-sending/1");
        Assert.That(email!.RootElement.GetProperty("data").GetProperty("markdown").GetString(), Does.Contain("How do you send email?"));
        using var llm = await client.GetFromJsonAsync<JsonDocument>("/api/functional-design/definitions/llm-configuration/2");
        Assert.That(llm!.RootElement.GetProperty("data").GetProperty("markdown").GetString(), Does.Contain("Llm:DefaultProvider"));
        using var missing = await client.GetAsync("/api/functional-design/definitions/sales-tax-and-posting/99");
        Assert.That(missing.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        using var unsafeRequest = await client.PostAsJsonAsync("/api/functional-design/sessions", new { });
        Assert.That(unsafeRequest.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }
}
