using System.Net;
using System.Text.Json;
using DERP.Configuration;
using DERP.FunctionalDesign;
using DERP.Llm;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace DERP.Web.Tests;

public sealed partial class WebWriteTests
{
    private const string LlmPath = "/llm/providers";
    private static SaveLlmSettings LlmRequest(string version, string provider = "none") => new()
    {
        ExpectedVersion = version, DefaultProvider = provider,
        Providers = LlmOptions.Providers.Select(p => new LlmProviderEdit
        { Provider = p, Model = "test-model", BaseUrl = p == "jev" ? "https://jev.example/v1" : LlmOptions.DefaultBaseUrl(p) }).ToList()
    };
    private static Dictionary<string, string> LlmForm(string html, string provider = "openai", string secret = "")
    {
        var fields = new Dictionary<string, string>
        { ["Input.ExpectedVersion"] = Hidden(html, "Input.ExpectedVersion"), ["Input.DefaultProvider"] = provider };
        for (var i = 0; i < LlmOptions.Providers.Count; i++)
        {
            fields[$"Input.Providers[{i}].Provider"] = LlmOptions.Providers[i];
            fields[$"Input.Providers[{i}].Model"] = ""; // Blank staged configuration is supported by model binding.
            fields[$"Input.Providers[{i}].BaseUrl"] = "";
            fields[$"Input.Providers[{i}].ApiKey"] = i == 0 ? secret : "";
        }
        return fields;
    }

    [Test]
    public async Task Llm_screen_keeps_keys_hidden_preserves_blank_keys_and_requires_antiforgery()
    {
        const string secret = "sk-private-llm-screen-secret";
        await using var db = EmailConfiguration();
        await new DerpConfigurationStore(db).SetManyAsync([
            new(LlmOptions.Key("openai", "ApiKey"), secret, "Development", "text/plain", "Keep key metadata"),
            new("Unrelated:LlmTest", "keep", "Development")]);
        var html = await Get(LlmPath);
        Assert.That(html, Does.Not.Contain(secret));
        Assert.That(html, Does.Contain("Set (hidden)").And.Contain("plaintext").And.Contain("Development"));
        Assert.That(await Get("/settings"), Does.Contain("href=\"/llm\""));
        using (var noCsrf = await client.PostAsync(LlmPath, new FormUrlEncodedContent(LlmForm(html))))
            Assert.That(noCsrf.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        using (var saved = await Post(LlmPath, LlmForm(html))) await AssertRedirect(saved);
        var key = await db.ConfigurationEntries.AsNoTracking().SingleAsync(e => e.Key == LlmOptions.Key("openai", "ApiKey") && e.EnvironmentName == "Development");
        Assert.That(key.Value, Is.EqualTo(secret));
        Assert.That(key.Description, Is.EqualTo("Keep key metadata"));
        Assert.That(await Get(LlmPath), Does.Not.Contain(secret));
        using (var stale = await Post(LlmPath, LlmForm(html, "kimi", "sk-stale-submission")))
        {
            Assert.That(stale.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
            var body = await stale.Content.ReadAsStringAsync();
            Assert.That(body, Does.Not.Contain("sk-stale-submission").And.Not.Contain(secret));
            Assert.That(Hidden(body, "Input.ExpectedVersion"), Is.EqualTo(Hidden(html, "Input.ExpectedVersion")));
        }
        html = await Get(LlmPath);
        var fields = LlmForm(html, "kimi", "sk-replacement");
        using (var saved = await Post(LlmPath, fields)) await AssertRedirect(saved);
        key = await db.ConfigurationEntries.AsNoTracking().SingleAsync(e => e.Id == key.Id);
        Assert.That(key.Value, Is.EqualTo("sk-replacement"));
        Assert.That(key.ModifiedBy, Is.EqualTo(FixtureAuthentication.ActorId));
        Assert.That(key.Description, Is.EqualTo("Keep key metadata"));
        html = await Get(LlmPath);
        fields = LlmForm(html); fields["Input.Providers[0].ClearApiKey"] = "true";
        using (var saved = await Post(LlmPath, fields)) await AssertRedirect(saved);
        Assert.That(await db.ConfigurationEntries.AsNoTracking().Where(e => e.Id == key.Id).Select(e => e.Value).SingleAsync(), Is.Empty);
        Assert.That(await db.ConfigurationEntries.SingleAsync(e => e.Key == "Unrelated:LlmTest"), Is.Not.Null);
    }

    [TestCase("provider")]
    [TestCase("url")]
    [TestCase("duplicate")]
    [TestCase("secret")]
    public async Task Llm_screen_rejects_invalid_values_atomically_without_reflecting_secrets(string failure)
    {
        var html = await Get(LlmPath);
        var fields = LlmForm(html, "openai", "sk-no-echo");
        if (failure == "provider") fields["Input.Providers[0].Provider"] = "unsupported";
        if (failure == "url") fields["Input.Providers[1].BaseUrl"] = "http://insecure.example/v1";
        if (failure == "duplicate") fields["Input.Providers[1].Provider"] = "openai";
        if (failure == "secret") fields["Input.Providers[0].ClearApiKey"] = "true";
        await using var source = NpgsqlDataSource.Create(connectionString);
        var settings = new LlmSettingsOperations(source, TimeProvider.System, new EmailActor(), new EmailAccess());
        var before = (await settings.Read("Development")).Version;
        using var invalid = await Post(LlmPath, fields);
        Assert.That(invalid.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await invalid.Content.ReadAsStringAsync(), Does.Not.Contain("sk-no-echo"));
        Assert.That((await settings.Read("Development")).Version, Is.EqualTo(before));
    }

    [Test]
    public async Task Llm_boundary_checks_permissions_inheritance_stale_versions_clear_and_noop()
    {
        await using var source = NpgsqlDataSource.Create(connectionString);
        var settings = new LlmSettingsOperations(source, TimeProvider.System, new EmailActor(), new EmailAccess());
        var scope = "LlmTest-" + Guid.NewGuid().ToString("N");
        await using var db = EmailConfiguration();
        var store = new DerpConfigurationStore(db);
        await store.SetAsync(new(LlmOptions.Key("jev", "ApiKey"), "global-private-key"));
        var first = await settings.Read(scope);
        Assert.That(first.Providers.Single(p => p.Provider == "jev").ApiKey, Is.EqualTo(new LlmSecretStatus(true, "")));
        Assert.That(JsonSerializer.Serialize(first), Does.Not.Contain("global-private-key"));
        var request = LlmRequest(first.Version);
        Assert.ThrowsAsync<UnauthorizedAccessException>(() => new LlmSettingsOperations(source, TimeProvider.System, new EmailActor(), new EmailAccess("ReadConfiguration")).Read(scope));
        Assert.ThrowsAsync<UnauthorizedAccessException>(() => new LlmSettingsOperations(source, TimeProvider.System, new EmailActor(), new EmailAccess("WriteConfiguration")).Save(scope, request));
        await store.SetAsync(new(LlmOptions.Key("jev", "ApiKey"), "changed-global-private-key"));
        Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => settings.Save(scope, request));
        Assert.That(await db.ConfigurationEntries.CountAsync(e => e.EnvironmentName == scope), Is.Zero);
        first = await settings.Read(scope);
        request = LlmRequest(first.Version, "jev"); request.Providers.Single(p => p.Provider == "jev").ClearApiKey = true;
        await settings.Save(scope, request);
        var saved = await settings.Read(scope);
        Assert.That(saved.Providers.Single(p => p.Provider == "jev").ApiKey, Is.EqualTo(new LlmSecretStatus(false, scope)));
        request.ExpectedVersion = saved.Version;
        await settings.Save(scope, request);
        Assert.That((await settings.Read(scope)).Version, Is.EqualTo(saved.Version));
        Assert.That(await db.ConfigurationEntries.Where(e => e.EnvironmentName == "" && e.Key == LlmOptions.Key("jev", "ApiKey")).Select(e => e.Value).SingleAsync(), Is.EqualTo("changed-global-private-key"));
    }

    [Test]
    public async Task Llm_settings_restore_inactive_rows_without_duplicates_or_cross_scope_writes()
    {
        await using var source = NpgsqlDataSource.Create(connectionString);
        var settings = new LlmSettingsOperations(source, TimeProvider.System, new EmailActor(), new EmailAccess());
        var scope = "LlmRestore-" + Guid.NewGuid().ToString("N");
        await using var db = EmailConfiguration();
        var key = LlmOptions.Key("kimi", "Model");
        await new DerpConfigurationStore(db).SetManyAsync([
            new(key, "retired-model", scope, "text/plain", "Retain metadata"),
            new(key, "other-model", scope + "-other")]);
        var row = await db.ConfigurationEntries.SingleAsync(e => e.Key == key && e.EnvironmentName == scope);
        row.IsActive = false;
        row.IsDeleted = true;
        await db.SaveChangesAsync();
        var snapshot = await settings.Read(scope);
        Assert.That(snapshot.Providers.Single(p => p.Provider == "kimi").Model.SourceEnvironment, Is.Null);
        await settings.Save(scope, LlmRequest(snapshot.Version));
        var restored = await db.ConfigurationEntries.IgnoreQueryFilters().AsNoTracking().SingleAsync(e => e.Key == key && e.EnvironmentName == scope);
        Assert.That(restored.Id, Is.EqualTo(row.Id));
        Assert.That(restored.IsActive && !restored.IsDeleted, Is.True);
        Assert.That(restored.Description, Is.EqualTo("Retain metadata"));
        Assert.That(restored.ModifiedBy, Is.EqualTo("email-settings-test"));
        Assert.That(await db.ConfigurationEntries.Where(e => e.Key == key && e.EnvironmentName == scope + "-other").Select(e => e.Value).SingleAsync(), Is.EqualTo("other-model"));
    }

    [Test]
    public async Task Llm_approved_diagnostics_use_only_fresh_saved_values()
    {
        await using var source = NpgsqlDataSource.Create(connectionString);
        var settings = new LlmSettingsOperations(source, TimeProvider.System, new EmailActor(), new EmailAccess());
        var request = LlmRequest((await settings.Read("Development")).Version, "kimi");
        request.Providers.Single(p => p.Provider == "kimi").ApiKey = "sk-test-saved-key";
        await settings.Save("Development", request);
        var store = new LlmStore(source, TimeProvider.System, new EmailActor(), new EmailAccess());
        var approvals = new LlmApprovalOperations(store, settings);
        var approvalId = await approvals.Save("Development", new() {
            Provider = "kimi", ModelId = "kimi-" + Guid.NewGuid().ToString("N"),
            ExpectedConnectionVersion = (await settings.Read("Development")).Version,
            Overrides = new() { TextOutput = true }
        });
        var approved = (await approvals.List("Development")).Single(a => a.Approval.Id == approvalId).Approval;
        var html = await Get(LlmPath);
        Assert.That(html, Does.Contain(approved.ModelId).And.Not.Contain("sk-test-saved-key"));
        var before = factory.LlmRequests.Calls;
        var values = new Dictionary<string, string> {
            ["approvalId"] = approved.Id.ToString(), ["expectedApprovalVersion"] = approved.Version.ToString(),
            ["expectedConnectionVersion"] = Hidden(html, "Input.ExpectedVersion"),
            ["Input.Providers[0].ApiKey"] = "sk-unsaved-must-not-be-used",
            ["Input.Providers[0].BaseUrl"] = "https://wrong.example/v1"
        };
        using (var noCsrf = await client.PostAsync(LlmPath + "?handler=Test", new FormUrlEncodedContent(values)))
            Assert.That(noCsrf.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        using (var tested = await Post(LlmPath + "?handler=Test", values))
            Assert.That(await tested.Content.ReadAsStringAsync(), Does.Contain("Test passed").And.Not.Contain("sk-unsaved"));
        Assert.That(factory.LlmRequests.Calls, Is.EqualTo(before + 1));
        Assert.That(factory.LlmRequests.Key, Is.EqualTo("sk-test-saved-key"));
        Assert.That(factory.LlmRequests.Body, Does.Contain(approved.ModelId));
        values["expectedConnectionVersion"] = "stale";
        using (var stale = await Post(LlmPath + "?handler=Test", values))
            Assert.That(stale.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        Assert.That(factory.LlmRequests.Calls, Is.EqualTo(before + 1));
        using var fake = new HttpClient(new LlmHttpTestHandler());
        var denied = new LlmApprovalOperations(new LlmStore(source, TimeProvider.System, new EmailActor(), new EmailAccess("TestLlmConnection")), settings);
        Assert.ThrowsAsync<UnauthorizedAccessException>(() => denied.Test("Development", approved.Id, approved.Version, "stale", new LlmHealthCheck(fake)));
    }

    [Test]
    public async Task Llm_legacy_route_redirects_GET_and_rejects_POST_without_mutation()
    {
        using var moved = await client.GetAsync("/settings/llm");
        Assert.That(moved.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(moved.Headers.Location!.OriginalString, Is.EqualTo("/llm/providers"));
        using var post = await client.PostAsync("/settings/llm", new FormUrlEncodedContent(new Dictionary<string, string> {
            ["__RequestVerificationToken"] = Hidden(await Get(LlmPath), "__RequestVerificationToken") }));
        Assert.That(post.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [Test]
    public async Task Llm_FDD_v3_applies_reviewed_intent_without_mutating_policy_or_making_calls()
    {
        var scope = "LlmV3-" + Guid.NewGuid().ToString("N");
        await using var serviceScope = factory.Services.CreateAsyncScope();
        var design = serviceScope.ServiceProvider.GetRequiredService<FunctionalDesignOperations>();
        var settings = serviceScope.ServiceProvider.GetRequiredService<LlmSettingsOperations>();
        var profiles = serviceScope.ServiceProvider.GetRequiredService<LlmProfileOperations>();
        var session = await design.Create(new(Guid.NewGuid(), Guid.NewGuid(), "LLM reviewed intent", "llm-configuration", 3, scope));
        await design.SaveAnswers(session.SessionId, new(Guid.NewGuid(), session.Version, [
            new("orchestration-intent", JsonSerializer.SerializeToElement("frontline-and-specialists")),
            new("approval-ownership", JsonSerializer.SerializeToElement("Reviewed by platform owner"), true, "Explicitly reviewed responsibility"),
            new("custom-metadata-policy", JsonSerializer.SerializeToElement("reviewed-custom")),
            new("default-profile-intent", JsonSerializer.SerializeToElement("Fast frontline with named specialists"), true, "Explicitly reviewed intent only") ]));
        var plan = await design.Preview(session.SessionId);
        Assert.That(plan.CanApply, Is.True);
        Assert.That(plan.Changes, Is.Empty);
        var before = (await settings.Read(scope)).Version;
        var calls = factory.LlmRequests.Calls;
        await design.Apply(session.SessionId, new(Guid.NewGuid(), plan.SessionVersion, plan.Fingerprint));
        Assert.That((await settings.Read(scope)).Version, Is.EqualTo(before));
        Assert.That((await profiles.List(scope)).Profiles, Is.Empty);
        Assert.That((await profiles.List(scope)).DefaultProfileId, Is.Null);
        Assert.That(factory.LlmRequests.Calls, Is.EqualTo(calls));
    }

    [Test]
    public async Task Llm_FDD_maps_only_default_provider_and_invalidates_stale_settings()
    {
        var scope = "LlmFdd-" + Guid.NewGuid().ToString("N");
        await using var serviceScope = factory.Services.CreateAsyncScope();
        var design = serviceScope.ServiceProvider.GetRequiredService<FunctionalDesignOperations>();
        var settings = serviceScope.ServiceProvider.GetRequiredService<LlmSettingsOperations>();
        var interview = await design.Create(new(Guid.NewGuid(), Guid.NewGuid(), "LLM intent", "llm-configuration", 1, scope));
        await design.SaveAnswers(interview.SessionId, new(Guid.NewGuid(), interview.Version,
            [new("default-provider", JsonSerializer.SerializeToElement("kimi"))]));
        var initial = await settings.Read(scope);
        var plan = await design.Preview(interview.SessionId);
        Assert.That(plan.CanApply, Is.True);
        Assert.That(plan.Changes.Select(c => c.Key), Is.EqualTo(new[] { LlmOptions.DefaultProviderKey }));
        var request = LlmRequest(initial.Version, "openai"); request.Providers[0].ApiKey = "sk-fdd-must-not-see";
        await settings.Save(scope, request);
        Assert.ThrowsAsync<DERP.Abstractions.OperationBlockedException>(() => design.Apply(interview.SessionId, new(Guid.NewGuid(), plan.SessionVersion, plan.Fingerprint)));
        var beforeFdd = await settings.Read(scope);
        plan = await design.Preview(interview.SessionId);
        Assert.That(JsonSerializer.Serialize(plan), Does.Not.Contain("sk-fdd-must-not-see"));
        await design.Apply(interview.SessionId, new(Guid.NewGuid(), plan.SessionVersion, plan.Fingerprint));
        Assert.That((await settings.Read(scope)).DefaultProvider.Value, Is.EqualTo("kimi"));
        Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => settings.Save(scope, LlmRequest(beforeFdd.Version)));
    }
}
