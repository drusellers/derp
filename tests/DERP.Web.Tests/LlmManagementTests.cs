using System.Net;
using System.Text.Json;
using DERP.Configuration;
using DERP.Llm;
using DERP.Migrations;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace DERP.Web.Tests;

public sealed partial class WebWriteTests
{
    private LlmStore LlmStoreFor(NpgsqlDataSource source, string? denied = null) => new(source, TimeProvider.System, new EmailActor(), new EmailAccess(denied));
    private LlmDbContext LlmDb() => new(ModuleContexts.Options<LlmDbContext>("llm", connectionString));
    private static IConfiguration EmptyLlmConfig => new ConfigurationBuilder().Build();
    private static string LlmScope() => "Llm-" + Guid.NewGuid().ToString("N");

    private async Task<Guid> ApproveCustom(LlmApprovalOperations approvals, LlmSettingsOperations settings, string scope,
        string provider = "openai", string? model = null) => await approvals.Save(scope, new()
    {
        Provider = provider, ModelId = model ?? Guid.NewGuid().ToString("N"), ExpectedConnectionVersion = (await settings.Read(scope)).Version,
        Overrides = new() { TextOutput = true, Reasoning = true, Efforts = ["low", "high"] }
    });

    [Test]
    public async Task Llm_catalog_refresh_is_durable_idempotent_and_retains_last_good_snapshot_on_failure()
    {
        await using var source = NpgsqlDataSource.Create(connectionString);
        var handler = new LlmHttpTestHandler { CatalogJsonOverride = LlmCatalogMetadataTests.Catalog };
        using var http = new HttpClient(handler);
        var operations = new LlmCatalogOperations(LlmStoreFor(source), new LlmModelCatalog(http, TimeProvider.System));
        Assert.That((await operations.Refresh()).Success, Is.True);
        await using var db = LlmDb();
        var before = await db.CatalogModels.AsNoTracking().SingleAsync(m => m.ProviderId == "openai" && m.ModelId == "model/test");
        var again = await operations.Refresh();
        Assert.That(again.Success && !again.Changed, Is.True);
        Assert.That((await db.CatalogModels.AsNoTracking().SingleAsync(m => m.Id == before.Id)).Version, Is.EqualTo(before.Version));
        Assert.That(handler.Key, Is.Null);
        handler.CatalogJsonOverride = "{}";
        var failed = await operations.Refresh();
        Assert.That(failed.Success, Is.False);
        Assert.That(failed.Status.ContentHash, Is.EqualTo(again.Status.ContentHash));
        Assert.That(failed.Status.LastFailure, Is.Not.Null);
        Assert.That((await new LlmCatalogOperations(LlmStoreFor(source), new LlmModelCatalog(http, TimeProvider.System)).Status()).Models, Is.GreaterThan(0));
        Assert.That(await Get("/llm/models?Provider=openai&Search=model/test"), Does.Contain("model/test").And.Contain("0.01234567"));
        Assert.That(handler.Calls, Is.EqualTo(3), "Web browsing must not download");
    }

    [Test]
    public async Task Llm_catalog_mapping_overrides_disappearance_and_manual_reset_are_explicit()
    {
        await using var source = NpgsqlDataSource.Create(connectionString);
        var handler = new LlmHttpTestHandler { CatalogJsonOverride = LlmCatalogMetadataTests.Catalog };
        using var http = new HttpClient(handler);
        var refresh = new LlmCatalogOperations(LlmStoreFor(source), new LlmModelCatalog(http, TimeProvider.System));
        await refresh.Refresh();
        var settings = new LlmSettingsOperations(source, TimeProvider.System, new EmailActor(), new EmailAccess());
        var approvals = new LlmApprovalOperations(LlmStoreFor(source), settings);
        var scope = LlmScope();
        var request = new SaveModelApproval { Provider = "openai", ModelId = "model/test", CatalogProviderId = "openai",
            ExpectedConnectionVersion = (await settings.Read(scope)).Version, Overrides = new() { InputPrice = 9m } };
        var id = await approvals.Save(scope, request);
        var row = (await approvals.List(scope)).Single();
        var profiles = new LlmProfileOperations(LlmStoreFor(source), EmptyLlmConfig);
        await profiles.Save(scope, new() { Name = "Catalog policy", Entries = [new() { Alias = "one", Role = "systemone", ApprovedModelId = id },
            new() { Alias = "deep", ApprovedModelId = id, Effort = "high" }] });
        var originalPolicy = await profiles.Resolve(scope, "Catalog policy");
        handler.CatalogJsonOverride = LlmCatalogMetadataTests.Catalog.Replace("\"reasoning\":true", "\"reasoning\":false");
        await refresh.Refresh();
        var changedPolicy = await profiles.Resolve(scope, "Catalog policy");
        Assert.That(changedPolicy.Problems.Select(p => p.Code), Does.Contain("unsupported-effort"));
        Assert.That(changedPolicy.PolicyVersion, Is.Not.EqualTo(originalPolicy.PolicyVersion));
        handler.CatalogJsonOverride = LlmCatalogMetadataTests.Catalog;
        await refresh.Refresh();
        Assert.That(row.Model.Facts.InputPrice, Is.EqualTo(9m));
        Assert.That(row.Model.Provenance["InputPrice"], Is.EqualTo("manual override"));
        request.Id = id; request.ExpectedVersion = row.Approval.Version;
        await approvals.Save(scope, request);
        Assert.That((await approvals.List(scope)).Single().Approval.Version, Is.EqualTo(row.Approval.Version));
        handler.CatalogJsonOverride = LlmHttpTestHandler.CatalogJson;
        await refresh.Refresh();
        row = (await approvals.List(scope)).Single();
        Assert.That(row.Approval.IsApproved, Is.True);
        Assert.That(row.Model.Warnings, Has.Some.Contains("No longer present"));
        Assert.That(row.Model.Facts.InputPrice, Is.EqualTo(9m));
        request.ExpectedVersion = row.Approval.Version; request.Overrides = new();
        await approvals.Save(scope, request);
        row = (await approvals.List(scope)).Single();
        Assert.That(row.Model.Facts.InputPrice, Is.Zero);
        Assert.That(row.Model.Provenance["InputPrice"], Is.EqualTo("catalog"));
        var connectionRequest = LlmRequest((await settings.Read(scope)).Version);
        connectionRequest.Providers.Single(p => p.Provider == "jev").BaseUrl = "https://different.example/v1";
        await settings.Save(scope, connectionRequest);
        var connectionVersion = (await settings.Read(scope)).Version;
        Assert.ThrowsAsync<ArgumentException>(() => approvals.Save(scope, new() { Provider = "jev", ModelId = "model/test", CatalogProviderId = "openai",
            ExpectedConnectionVersion = connectionVersion }));
    }

    [Test]
    public async Task Llm_named_profiles_resolve_both_roles_efforts_defaults_and_revocation_without_fallback()
    {
        await using var source = NpgsqlDataSource.Create(connectionString);
        var scope = LlmScope();
        var settings = new LlmSettingsOperations(source, TimeProvider.System, new EmailActor(), new EmailAccess());
        var store = LlmStoreFor(source);
        var approvals = new LlmApprovalOperations(store, settings);
        var connection = new SaveLlmConnections { ExpectedVersion = (await settings.Read(scope)).Version,
            Providers = LlmOptions.Providers.Select(p => new LlmConnectionEdit { Provider = p, BaseUrl = p == "jev" ? "https://jev.example/v1" : LlmOptions.DefaultBaseUrl(p) }).ToList() };
        await settings.SaveConnections(scope, connection);
        var first = await ApproveCustom(approvals, settings, scope, "jev");
        var second = await ApproveCustom(approvals, settings, scope);
        var profiles = new LlmProfileOperations(store, EmptyLlmConfig);
        Assert.That((await profiles.Resolve(scope)).Problems.Single().Code, Is.EqualTo("missing-profile"));
        var request = new LlmProfileEdit { Name = "Frontline", Entries = [
            new() { Alias = "front", Role = "systemone", ApprovedModelId = first },
            new() { Alias = "low", ApprovedModelId = first, Effort = "low" },
            new() { Alias = "high", ApprovedModelId = second, Effort = "high" }] };
        var id = await profiles.Save(scope, request);
        await profiles.SetDefault(scope, id, null);
        var resolved = await profiles.Resolve(scope);
        Assert.That(resolved.IsValid, Is.True);
        Assert.That(resolved.SystemTwo.Select(e => e.Effort), Is.EquivalentTo(new[] { "low", "high" }));
        Assert.That(resolved.CredentialsPresent, Is.False);
        Assert.That(resolved.SystemOne!.ApprovalId, Is.EqualTo(first));
        Assert.That(JsonSerializer.Serialize(resolved), Does.Not.Contain("ApiKey"));
        var version = (await profiles.List(scope)).Profiles.Single().Profile.Version;
        request.Id = id; request.ExpectedVersion = version;
        await profiles.Save(scope, request);
        Assert.That((await profiles.List(scope)).Profiles.Single().Profile.Version, Is.EqualTo(version), "No-op preserves version");
        request.Entries[1].Effort = "invented";
        Assert.ThrowsAsync<ArgumentException>(() => profiles.Save(scope, request));
        request.Entries[1].Effort = "high";
        await profiles.Save(scope, request);
        Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => profiles.Save(scope, request));
        var revoked = (await approvals.List(scope)).Single(a => a.Approval.Id == second).Approval;
        await approvals.Save(scope, new() { Id = revoked.Id, ExpectedVersion = revoked.Version, Provider = revoked.Provider,
            ModelId = revoked.ModelId, ExpectedConnectionVersion = (await settings.Read(scope)).Version, IsApproved = false,
            Overrides = JsonSerializer.Deserialize<ModelOverrides>(revoked.Overrides)! });
        resolved = await profiles.Resolve(scope);
        Assert.That(resolved.IsValid, Is.False);
        Assert.That(resolved.Problems.Select(p => p.Code), Does.Contain("revoked"));
        Assert.That((await profiles.List(scope)).DefaultProfileId, Is.EqualTo(id));
        Assert.That((await profiles.Resolve(scope + "-other", "Frontline")).IsValid, Is.False);
        Assert.ThrowsAsync<ArgumentException>(() => profiles.SetDefault(scope + "-other", id, null));
    }

    [Test]
    public async Task Llm_endpoint_change_host_override_and_capability_loss_block_resolution()
    {
        await using var source = NpgsqlDataSource.Create(connectionString);
        var scope = LlmScope();
        var settings = new LlmSettingsOperations(source, TimeProvider.System, new EmailActor(), new EmailAccess());
        var store = LlmStoreFor(source); var approvals = new LlmApprovalOperations(store, settings);
        var model = await ApproveCustom(approvals, settings, scope);
        var profiles = new LlmProfileOperations(store, EmptyLlmConfig);
        await profiles.Save(scope, new() { Name = "Solo", Entries = [new() { Role = "systemone", Alias = "one", ApprovedModelId = model }] });
        Assert.That((await profiles.Resolve(scope, "Solo")).IsValid, Is.True);
        var overrides = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { [LlmOptions.Key("openai", "BaseUrl")] = "https://wrong.example/v1" }).Build();
        Assert.That((await new LlmProfileOperations(store, overrides).Resolve(scope, "Solo")).Problems.Select(p => p.Code), Does.Contain("endpoint-changed"));
        var request = LlmRequest((await settings.Read(scope)).Version);
        request.Providers[0].BaseUrl = "https://new.example/v1";
        await settings.Save(scope, request);
        Assert.That((await profiles.Resolve(scope, "Solo")).Problems.Select(p => p.Code), Does.Contain("endpoint-changed"));
        var row = (await approvals.List(scope)).Single().Approval;
        await approvals.Save(scope, new() { Id = row.Id, ExpectedVersion = row.Version, Provider = row.Provider, ModelId = row.ModelId,
            ExpectedConnectionVersion = (await settings.Read(scope)).Version, Overrides = new() { TextOutput = true } });
        Assert.That((await profiles.Resolve(scope, "Solo")).IsValid, Is.True);
    }

    [Test]
    public async Task Llm_management_UI_creates_custom_approvals_profiles_and_explicit_defaults()
    {
        var suffix = Guid.NewGuid().ToString("N");
        const string modelPath = "/llm/models/edit";
        var newModel = await Get(modelPath);
        var values = new Dictionary<string, string> {
            ["Input.ExpectedConnectionVersion"] = Hidden(newModel, "Input.ExpectedConnectionVersion"),
            ["Input.Provider"] = "openai", ["Input.ModelId"] = "ui-" + suffix, ["Input.IsApproved"] = "true",
            ["Input.Overrides.TextOutput"] = "true", ["Input.Overrides.Reasoning"] = "true", ["ManualEfforts"] = "low,high"
        };
        using var saved = await Post(modelPath, values);
        var warehouse = await AssertRedirect(saved);
        var modelId = Guid.Parse(warehouse.Split('/').Last());
        var detail = await Get(warehouse);
        Assert.That(detail, Does.Contain("manual override").And.Contain("ui-" + suffix));
        const string newProfilePath = "/llm/profiles/edit";
        var profile = new Dictionary<string, string> {
            ["Input.Name"] = "UI " + suffix, ["Input.IsActive"] = "true", ["Input.Entries[0].Role"] = "systemone",
            ["Input.Entries[0].Alias"] = "front", ["Input.Entries[0].ApprovedModelId"] = modelId.ToString()
        };
        using (var rows = await Post(newProfilePath + "?handler=Rows", profile))
            Assert.That(await rows.Content.ReadAsStringAsync(), Does.Contain("Input.Entries[1].Alias"));
        profile["Input.Entries[1].Role"] = "systemtwo"; profile["Input.Entries[1].Alias"] = "low";
        profile["Input.Entries[1].ApprovedModelId"] = modelId.ToString(); profile["Input.Entries[1].Effort"] = "low";
        profile["Input.Entries[2].Role"] = "systemtwo"; profile["Input.Entries[2].Alias"] = "high";
        profile["Input.Entries[2].ApprovedModelId"] = modelId.ToString(); profile["Input.Entries[2].Effort"] = "high";
        using var savedProfile = await Post(newProfilePath, profile);
        var profileWarehouse = await AssertRedirect(savedProfile);
        var profileId = Guid.Parse(profileWarehouse.Split('/').Last());
        Assert.That(await Get(profileWarehouse), Does.Contain("Saved policy: Valid").And.Contain("Declared effort choices: low, high"));
        await using var source = NpgsqlDataSource.Create(connectionString);
        var profiles = new LlmProfileOperations(LlmStoreFor(source), EmptyLlmConfig);
        var before = await profiles.List("Development");
        using var madeDefault = await Post("/llm/profiles?handler=Default", new() {
            ["profileId"] = profileId.ToString(), ["expectedVersion"] = before.DefaultVersion?.ToString() ?? "" });
        await AssertRedirect(madeDefault);
        Assert.That((await profiles.Resolve("Development")).ProfileId, Is.EqualTo(profileId));
        var overview = await Get("/llm");
        Assert.That(overview, Does.Contain("UI " + suffix));
        Assert.That(await Get("/settings"), Does.Contain(">LLM Settings</a>"));
        Assert.That(overview, Does.Not.Contain("<summary>LLM management</summary>"));
        var profileList = await Get("/llm/profiles");
        Assert.That(profileList, Does.Match("""(?s)<form[^>]*class="filters"[^>]*>.*?<label for="profileId">.*?<select[^>]*id="profileId".*?</select>\s*</label>\s*<button type="submit">Set default</button>"""));
        Assert.That(overview, Does.Not.Contain("<p class=\"nav-heading\">LLM management</p>"));
        profile.Remove("__RequestVerificationToken");
        using var noCsrf = await client.PostAsync(newProfilePath, new FormUrlEncodedContent(profile));
        Assert.That(noCsrf.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [Test]
    public async Task Llm_connection_only_saves_preserve_legacy_preferences_and_noop_versions()
    {
        await using var source = NpgsqlDataSource.Create(connectionString);
        var scope = LlmScope();
        var settings = new LlmSettingsOperations(source, TimeProvider.System, new EmailActor(), new EmailAccess());
        await settings.Save(scope, LlmRequest((await settings.Read(scope)).Version, "kimi"));
        var snapshot = await settings.Read(scope);
        var request = new SaveLlmConnections { ExpectedVersion = snapshot.Version, Providers = snapshot.Providers.Select(p => new LlmConnectionEdit { Provider = p.Provider, BaseUrl = p.BaseUrl.Value }).ToList() };
        await settings.SaveConnections(scope, request);
        Assert.That((await settings.Read(scope)).Version, Is.EqualTo(snapshot.Version));
        request.Providers[0].BaseUrl = "https://changed.example/v1";
        await settings.SaveConnections(scope, request);
        var after = await settings.Read(scope);
        Assert.That(after.DefaultProvider, Is.EqualTo(snapshot.DefaultProvider));
        Assert.That(after.Providers.Select(p => p.Model), Is.EqualTo(snapshot.Providers.Select(p => p.Model)));
    }

    private sealed class BlockingCatalogHandler(TaskCompletionSource entered, TaskCompletionSource release, string json) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            entered.TrySetResult(); await release.Task.WaitAsync(ct);
            return new(HttpStatusCode.OK) { Content = new StringContent(json) };
        }
    }

    [Test]
    public async Task Llm_cross_connection_refresh_is_serialized_and_cancellation_preserves_catalog()
    {
        await using var source = NpgsqlDataSource.Create(connectionString);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var firstHttp = new HttpClient(new BlockingCatalogHandler(entered, release, LlmCatalogMetadataTests.Catalog));
        var secondHandler = new LlmHttpTestHandler();
        using var secondHttp = new HttpClient(secondHandler);
        var first = new LlmCatalogOperations(LlmStoreFor(source), new LlmModelCatalog(firstHttp, TimeProvider.System)).Refresh();
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var operations = new LlmCatalogOperations(LlmStoreFor(source), new LlmModelCatalog(secondHttp, TimeProvider.System));
        var second = operations.Refresh();
        try { await Task.Delay(100); Assert.That(secondHandler.Calls, Is.Zero, "Second process must wait before fetching"); }
        finally { release.TrySetResult(); }
        await first; var published = await second;
        Assert.That((await operations.Status()).ContentHash, Is.EqualTo(published.Status.ContentHash));
        using var cancel = new CancellationTokenSource(); cancel.Cancel();
        Assert.CatchAsync<OperationCanceledException>(() => operations.Refresh(cancel.Token));
        Assert.That((await operations.Status()).ContentHash, Is.EqualTo(published.Status.ContentHash));
    }

    [TestCase("negative")]
    [TestCase("oversized")]
    public async Task Llm_invalid_downloads_do_not_replace_the_catalog(string failure)
    {
        await using var source = NpgsqlDataSource.Create(connectionString);
        var handler = new LlmHttpTestHandler(); using var http = new HttpClient(handler);
        var operations = new LlmCatalogOperations(LlmStoreFor(source), new LlmModelCatalog(http, TimeProvider.System));
        var first = await operations.Refresh();
        handler.CatalogJsonOverride = failure == "negative" ? LlmCatalogMetadataTests.Catalog.Replace("\"input\":0,", "\"input\":-1,") : new string('x', 16 * 1024 * 1024 + 1);
        var failed = await operations.Refresh();
        Assert.That(failed.Success, Is.False);
        Assert.That(failed.Status.ContentHash, Is.EqualTo(first.Status.ContentHash));
    }

    [Test]
    public async Task Llm_schema_enforces_system_one_and_environment_references()
    {
        await using var db = LlmDb();
        var profile = new LlmProfile { Id = Guid.NewGuid(), EnvironmentName = LlmScope(), Name = "Invalid", NormalizedName = "INVALID" };
        db.Profiles.Add(profile);
        Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        db.ChangeTracker.Clear();
        Assert.That(await db.Profiles.AnyAsync(p => p.Id == profile.Id), Is.False);
        await using var source = NpgsqlDataSource.Create(connectionString);
        var settings = new LlmSettingsOperations(source, TimeProvider.System, new EmailActor(), new EmailAccess());
        var approvals = new LlmApprovalOperations(LlmStoreFor(source), settings);
        var approved = await ApproveCustom(approvals, settings, LlmScope());
        profile.IsActive = false;
        db.Profiles.Add(profile);
        db.ProfileEntries.Add(new() { Id = Guid.NewGuid(), EnvironmentName = profile.EnvironmentName, ProfileId = profile.Id, ApprovedModelId = approved, Alias = "one", Role = "systemone" });
        Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [TestCase("ReadLlm")]
    [TestCase("ManageLlm")]
    [TestCase("RefreshLlmCatalog")]
    public async Task Llm_management_permissions_are_independently_checked(string denied)
    {
        await using var source = NpgsqlDataSource.Create(connectionString);
        var scope = LlmScope(); var store = LlmStoreFor(source, denied);
        var profiles = new LlmProfileOperations(store, EmptyLlmConfig);
        using var client = new HttpClient(new LlmHttpTestHandler());
        if (denied == "ReadLlm") Assert.ThrowsAsync<UnauthorizedAccessException>(() => profiles.Resolve(scope));
        if (denied == "ManageLlm") Assert.ThrowsAsync<UnauthorizedAccessException>(() => profiles.Save(scope, new()));
        if (denied == "RefreshLlmCatalog") Assert.ThrowsAsync<UnauthorizedAccessException>(() => new LlmCatalogOperations(store, new LlmModelCatalog(client, TimeProvider.System)).Refresh());
    }
}
