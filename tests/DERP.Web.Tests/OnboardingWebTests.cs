using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using DERP.Abstractions.Onboarding;
using DERP.FunctionalDesign;
using DERP.GL;
using DERP.Migrations;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace DERP.Web.Tests;

[NonParallelizable]
public sealed class OnboardingWebTests
{
    private DerpWebApiTests.DerpWebApplicationFactory factory = null!;
    private HttpClient client = null!;
    private string connection = "";
    private Guid company;
    private Guid account;
    [SetUp]
    public async Task Setup()
    {
        company = Guid.NewGuid();
        var settings = new Npgsql.NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("DERP_WEB_TEST_POSTGRES_CONNECTION_STRING") ?? ModuleContexts.DesignTimeConnection)
            { Database = "derp_onboarding_web_" + Guid.NewGuid().ToString("N") };
        connection = settings.ConnectionString;
        var contexts = ModuleContexts.CreateAll(connection);
        try
        {
            foreach (var db in contexts) await db.Database.MigrateAsync();
            var gl = contexts.OfType<GlDbContext>().Single();
            var entity = new Account("1000", "Cash", AccountType.Asset); gl.Add(entity); await gl.SaveChangesAsync(); account = entity.Id;
        }
        finally { foreach (var db in contexts) await db.DisposeAsync(); }
        factory = new(new Dictionary<string, string?> { ["ConnectionStrings:Derp"] = connection, ["DERP_ONBOARDING_COMPANY_ID"] = company.ToString() });
        client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
    }
    [TearDown]
    public async Task Cleanup()
    {
        client.Dispose(); await factory.DisposeAsync();
        await using var db = new GlDbContext(ModuleContexts.Options<GlDbContext>("gl", connection));
        await db.Database.EnsureDeletedAsync();
    }
    private async Task<string> Html(string url)
    {
        using var response = await client.GetAsync(url);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), await response.Content.ReadAsStringAsync());
        return await response.Content.ReadAsStringAsync();
    }
    private static string Hidden(string html, string name) => WebUtility.HtmlDecode(Regex.Match(html,
        "<input(?=[^>]*name=\"" + Regex.Escape(name) + "\")(?=[^>]*value=\"([^\"]*)\")[^>]*>").Groups[1].Value);
    private async Task<HttpResponseMessage> Post(string url, Dictionary<string, string> values)
    {
        values["__RequestVerificationToken"] = Hidden(await Html(url.Split('?')[0]), "__RequestVerificationToken");
        return await client.PostAsync(url, new FormUrlEncodedContent(values));
    }
    private async Task<string> Start()
    {
        var html = await Html("/onboarding");
        using var response = await Post("/onboarding", new() { ["CommandId"] = Hidden(html, "CommandId"), ["OnboardingId"] = Hidden(html, "OnboardingId") });
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect), await response.Content.ReadAsStringAsync());
        return response.Headers.Location!.ToString();
    }
    [Test]
    public async Task Razor_discovery_promotion_configuration_verification_and_completion_work_without_javascript()
    {
        var path = await Start(); var html = await Html(path); var id = Guid.Parse(path.Split('/').Last());
        using (var note = await Post(path + "?handler=Note", new() {
            ["Note.CommandId"] = Hidden(html, "Note.CommandId"), ["Note.ExpectedVersion"] = Hidden(html, "Note.ExpectedVersion"),
            ["Note.ModuleId"] = "GL", ["Note.Text"] = "<script>alert(1)</script> Fiscal year begins in July" }))
            Assert.That(note.StatusCode, Is.EqualTo(HttpStatusCode.Redirect), await note.Content.ReadAsStringAsync());
        html = await Html(path);
        Assert.That(html, Does.Contain("&lt;script&gt;").And.Not.Contain("<script>alert(1)</script>"));
        using var scope = factory.Services.CreateScope(); var service = scope.ServiceProvider.GetRequiredService<IOnboardingService>();
        var discovery = (await service.History(company, id)).Rows.Single(e => e.EntryType == OnboardingEntryType.Note);
        using (var promoted = await Post(path + "?handler=Promote", new() {
            ["Promotion.CommandId"] = Hidden(html, "Promotion.CommandId"), ["Promotion.ExpectedVersion"] = Hidden(html, "Promotion.ExpectedVersion"),
            ["Promotion.EntryId"] = discovery.Id.ToString(), ["Promotion.ModuleId"] = "GL", ["Promotion.SectionId"] = "gl.setup",
            ["Promotion.Title"] = "Review July fiscal year", ["Promotion.Kind"] = "Task", ["Promotion.Required"] = "false", ["Promotion.Reason"] = "Customer discovery" }))
            Assert.That(promoted.StatusCode, Is.EqualTo(HttpStatusCode.Redirect), await promoted.Content.ReadAsStringAsync());
        var chart = (await service.Items(company, id)).Rows.Single(i => i.Definition.Id == "gl.chart-of-accounts");
        var itemPath = path + "/items/" + chart.Id; html = await Html(itemPath);
        Assert.That(html, Does.Contain("link validated configuration evidence"));
        using (var invalid = await Post(itemPath + "?handler=Link", new() {
            ["Reference.CommandId"] = Hidden(html, "Reference.CommandId"), ["Reference.ExpectedVersion"] = Hidden(html, "Reference.ExpectedVersion"),
            ["Reference.Type"] = "GL/account", ["Reference.Id"] = Guid.NewGuid().ToString(), ["Reference.Reason"] = "Keep this rationale" }))
        {
            Assert.That(invalid.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(await invalid.Content.ReadAsStringAsync(), Does.Contain("Keep this rationale"));
        }
        using (var linked = await Post(itemPath + "?handler=Link", new() {
            ["Reference.CommandId"] = Guid.NewGuid().ToString(), ["Reference.ExpectedVersion"] = Hidden(html, "Reference.ExpectedVersion"),
            ["Reference.Type"] = "GL/account", ["Reference.Id"] = account.ToString(), ["Reference.Reason"] = "Existing active chart evidence" }))
            Assert.That(linked.StatusCode, Is.EqualTo(HttpStatusCode.Redirect), await linked.Content.ReadAsStringAsync());
        html = await Html(itemPath); Assert.That(html, Does.Contain("/finance/accounts/" + account));
        using (var verified = await Post(itemPath + "?handler=Verify", new() {
            ["Verification.CommandId"] = Hidden(html, "Verification.CommandId"), ["Verification.ExpectedVersion"] = Hidden(html, "Verification.ExpectedVersion"),
            ["Verification.Reason"] = "Reviewed the complete chart; account is representative evidence" }))
            Assert.That(verified.StatusCode, Is.EqualTo(HttpStatusCode.Redirect), await verified.Content.ReadAsStringAsync());
        html = await Html(path);
        using (var completed = await Post(path + "?handler=Complete", new() {
            ["Completion.CommandId"] = Hidden(html, "Completion.CommandId"), ["Completion.ExpectedVersion"] = Hidden(html, "Completion.ExpectedVersion"), ["Completion.Reason"] = "Required setup verified" }))
            Assert.That(completed.StatusCode, Is.EqualTo(HttpStatusCode.Redirect), await completed.Content.ReadAsStringAsync());
        Assert.That(await Html(path), Does.Contain("Completed").And.Not.Contain("Record discovery</h2>"));
    }
    [Test]
    public async Task Http_requires_antiforgery_company_access_and_fresh_versions()
    {
        var prefix = $"/api/companies/{company}/onboarding";
        using var noToken = await client.PostAsJsonAsync(prefix, new StartOnboarding(Guid.NewGuid(), Guid.NewGuid()));
        Assert.That(noToken.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        using var foreign = await client.GetAsync($"/api/companies/{Guid.NewGuid()}/onboarding");
        Assert.That(foreign.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        using var tokens = await client.GetFromJsonAsync<JsonDocument>("/api/antiforgery");
        client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", tokens!.RootElement.GetProperty("data").GetProperty("requestToken").GetString());
        var id = Guid.NewGuid();
        using var started = await client.PostAsJsonAsync(prefix, new StartOnboarding(Guid.NewGuid(), id));
        Assert.That(started.StatusCode, Is.EqualTo(HttpStatusCode.OK), await started.Content.ReadAsStringAsync());
        using var stale = await client.PostAsJsonAsync(prefix + "/" + id + "/cancel", new OnboardingCommand(Guid.NewGuid(), Guid.NewGuid(), "Stale"));
        Assert.That(stale.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        using var limit = await client.GetAsync(prefix + "/" + id + "/history?limit=10000");
        Assert.That(limit.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        using var detail = await client.GetAsync(prefix + "/" + id);
        Assert.That(detail.Headers.CacheControl?.NoStore, Is.True);
    }
    [Test]
    public async Task Accounting_period_evidence_uses_GL_ownership_versions_and_does_not_reopen_closed_months()
    {
        var path = await Start(); var id = Guid.Parse(path.Split('/').Last());
        using var scope = factory.Services.CreateScope();
        var periods = scope.ServiceProvider.GetRequiredService<GlPeriodOperations>();
        await periods.CreateYear(Guid.NewGuid(), 2030);
        var january = (await periods.List(2030)).Single(p => p.Month == 1);
        var service = scope.ServiceProvider.GetRequiredService<IOnboardingService>();
        var fiscal = (await service.Items(company, id)).Rows.Single(i => i.Definition.Id == "gl.fiscal-year");
        Assert.That(fiscal.Definition.Version, Is.EqualTo(2));
        var root = await service.Detail(company, id);
        Assert.ThrowsAsync<DERP.Abstractions.OperationBlockedException>(() => service.Verify(company, id, fiscal.Id,
            new(Guid.NewGuid(), root.Onboarding.Version, "Cannot verify without period evidence")));
        var linked = await service.Link(company, id, fiscal.Id, new(Guid.NewGuid(), root.Onboarding.Version, "Reviewed calendar year", new("GL", "accounting-period", january.Id)));
        await periods.Close(Guid.NewGuid(), january.Id, january.Version, "January closed after reconciliation");
        Assert.ThrowsAsync<DERP.Abstractions.OperationBlockedException>(() => service.Verify(company, id, fiscal.Id,
            new(Guid.NewGuid(), linked.Version, "Period version changed")));
        var refreshed = await service.Link(company, id, fiscal.Id, new(Guid.NewGuid(), linked.Version, "Retain the reviewed closed month", new("GL", "accounting-period", january.Id)));
        await service.Verify(company, id, fiscal.Id, new(Guid.NewGuid(), refreshed.Version, "Review covers all twelve months, not open-for-posting readiness"));
        var html = await Html(path + "/items/" + fiscal.Id);
        Assert.That(html, Does.Contain("/finance/periods/" + january.Id).And.Contain("January 2030"));
        Assert.That((await periods.Detail(january.Id)).Period.Status, Is.EqualTo(AccountingPeriodStatus.Closed));
        Assert.That(await periods.History(2030), Has.Count.EqualTo(2));
        Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.ItemDetail(Guid.NewGuid(), id, fiscal.Id));
    }

    [Test]
    public async Task Learning_links_and_named_actions_are_read_only_and_cover_blocked_and_completed_states()
    {
        var guide = await Html("/onboarding/learn");
        foreach (var anchor in new[] { "purpose", "discovery", "configuration", "verification", "history", "example" })
            Assert.That(guide, Does.Contain("id=\"" + anchor + "\""));
        Assert.That(guide, Does.Contain("January").And.Contain("/edi/learn/trading-partners"));
        var guideArticle = Regex.Match(guide, "<article class=\"gl-guide\">[\\s\\S]*?</article>").Value;
        Assert.That(guideArticle, Is.Not.Empty.And.Not.Contain("<form"));
        var path = await Start();
        var html = await Html(path);
        Assert.That(html, Does.Contain("/onboarding/learn#discovery").And.Contain("decision-action__form").And.Contain("aria-labelledby="));
        using var blocked = await Post(path + "?handler=Complete", new()
        {
            ["Completion.CommandId"] = Hidden(html, "Completion.CommandId"), ["Completion.ExpectedVersion"] = Hidden(html, "Completion.ExpectedVersion"),
            ["Completion.Reason"] = "Must not complete yet"
        });
        var blockedHtml = await blocked.Content.ReadAsStringAsync();
        Assert.That(blockedHtml, Does.Contain("All required items have been verified?").And.Contain("Failed"));
        Assert.That(blockedHtml, Does.Contain("Must not complete yet"));
        html = await Html(path);
        using var cancelled = await Post(path + "?handler=Cancel", new()
        {
            ["Cancellation.CommandId"] = Hidden(html, "Cancellation.CommandId"), ["Cancellation.ExpectedVersion"] = Hidden(html, "Cancellation.ExpectedVersion"),
            ["Cancellation.Reason"] = "Not proceeding"
        });
        Assert.That(cancelled.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(await Html(path), Does.Contain("/onboarding/learn#discovery").And.Not.Contain("decision-action__form"));
    }

    [Test]
    public async Task Missing_or_changed_bootstrap_binding_never_exposes_another_company()
    {
        await Start();
        foreach (var configured in new[] { "", Guid.NewGuid().ToString() })
        {
            await using var unboundFactory = new DerpWebApiTests.DerpWebApplicationFactory(new Dictionary<string, string?>
            { ["ConnectionStrings:Derp"] = connection, ["DERP_ONBOARDING_COMPANY_ID"] = configured });
            using var unbound = unboundFactory.CreateClient();
            using var index = await unbound.GetAsync("/onboarding");
            var html = await index.Content.ReadAsStringAsync();
            if (configured.Length == 0)
            {
                Assert.That(index.StatusCode, Is.EqualTo(HttpStatusCode.OK));
                Assert.That(html, Does.Contain("Configure DERP_ONBOARDING_COMPANY_ID").And.Not.Contain("Start onboarding</button>"));
            }
            else Assert.That(index.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
            using var foreign = await unbound.GetAsync($"/api/companies/{company}/onboarding");
            Assert.That(foreign.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        }
    }

    [Test]
    public async Task Fdd_interviews_and_application_receipts_can_be_linked_without_reapplying_configuration()
    {
        var path = await Start(); var id = Guid.Parse(path.Split('/').Last());
        using var scope = factory.Services.CreateScope();
        var design = scope.ServiceProvider.GetRequiredService<FunctionalDesignOperations>();
        var created = await design.Create(new(Guid.NewGuid(), Guid.NewGuid(), "Email setup", "email-sending", 1));
        var answered = await design.SaveAnswers(created.SessionId, new(Guid.NewGuid(), created.Version,
            [new DesignAnswer("email-provider", JsonSerializer.SerializeToElement("null"), false, null)]));
        var plan = await design.Preview(created.SessionId);
        var applied = await design.Apply(created.SessionId, new(Guid.NewGuid(), answered.Version, plan.Fingerprint));
        var service = scope.ServiceProvider.GetRequiredService<IOnboardingService>();
        var item = (await service.Items(company, id)).Rows.Single(i => i.Definition.Id == "gl.revenue-policy");
        var root = await service.Detail(company, id);
        var chart = (await service.Items(company, id)).Rows.Single(i => i.Definition.Id == "gl.chart-of-accounts");
        Assert.ThrowsAsync<ArgumentException>(() => service.Link(company, id, chart.Id,
            new(Guid.NewGuid(), root.Onboarding.Version, "Not chart evidence", new("FDD", "interview", created.SessionId))));
        var linked = await service.Link(company, id, item.Id, new(Guid.NewGuid(), root.Onboarding.Version, "Retain setup interview", new("FDD", "interview", created.SessionId)));
        await service.Link(company, id, item.Id, new(Guid.NewGuid(), linked.Version, "Retain application evidence", new("FDD", "receipt", applied.CommandId)));
        var html = await Html(path + "/items/" + item.Id);
        Assert.That(html, Does.Contain("/functional-design/" + created.SessionId));
        Assert.That((await design.Detail(created.SessionId)).History.Count, Is.EqualTo(3));
    }
}
