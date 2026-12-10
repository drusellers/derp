using System.Net;
using System.Text.Json;
using DERP.Configuration;
using DERP.FunctionalDesign;
using DERP.OrderToCash;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace DERP.Web.Tests;

public sealed partial class WebWriteTests
{
    private const string FedExPath = "/settings/freight/fedex";
    private static Dictionary<string, string> FedExForm(string html) => new()
    {
        ["Input.ExpectedVersion"] = Hidden(html, "Input.ExpectedVersion"),
        ["Input.AccountNumber"] = "", ["Input.ApiKey"] = "", ["Input.ApiSecret"] = ""
    };

    [Test]
    public async Task FedEx_setup_hides_credentials_requires_antiforgery_and_preserves_blank_values()
    {
        await using var db = EmailConfiguration();
        await new DerpConfigurationStore(db).SetManyAsync([
            new(FedExOptions.ApiKeyKey, "fedex-private-key", "Development", "text/plain", "Keep metadata"),
            new(FedExOptions.ApiSecretKey, "fedex-private-secret", "Development"),
            new(FedExOptions.AccountNumberKey, "987654321", "Development"),
            new("Unrelated:FedExTest", "keep", "Development")]);
        var html = await Get(FedExPath);
        Assert.That(html, Does.Contain("Set (hidden)").And.Contain("plaintext").And.Contain("Sandbox only"));
        Assert.That(html, Does.Not.Contain("fedex-private-key").And.Not.Contain("fedex-private-secret").And.Not.Contain("987654321"));
        Assert.That(await Get("/settings"), Does.Contain("href=\"" + FedExPath + "\""));
        Assert.That(await Get("/settings/freight"), Does.Contain(FedExPath));
        using (var missing = await client.PostAsync(FedExPath, new FormUrlEncodedContent(FedExForm(html))))
            Assert.That(missing.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        using (var saved = await Post(FedExPath, FedExForm(html))) await AssertRedirect(saved);
        var row = await db.ConfigurationEntries.AsNoTracking().SingleAsync(e => e.Key == FedExOptions.ApiKeyKey && e.EnvironmentName == "Development");
        Assert.That(row.Value, Is.EqualTo("fedex-private-key"));
        var fields = FedExForm(await Get(FedExPath)); fields["Input.ApiKey"] = "fedex-replacement-key";
        using (var saved = await Post(FedExPath, fields)) await AssertRedirect(saved);
        var updated = await db.ConfigurationEntries.AsNoTracking().SingleAsync(e => e.Id == row.Id);
        Assert.That(updated.Description, Is.EqualTo("Keep metadata"));
        Assert.That(updated.ModifiedBy, Is.EqualTo(FixtureAuthentication.ActorId));
        fields["Input.ApiKey"] = "must-not-echo-stale-key";
        using (var stale = await Post(FedExPath, fields))
        {
            Assert.That(stale.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
            var body = await stale.Content.ReadAsStringAsync();
            Assert.That(body, Does.Not.Contain("must-not-echo-stale-key").And.Not.Contain("fedex-replacement-key"));
            Assert.That(Hidden(body, "Input.ExpectedVersion"), Is.EqualTo(fields["Input.ExpectedVersion"]));
        }
        var diagnostics = await Get("/configuration?ShowValues=true&Search=Freight:FedEx");
        Assert.That(diagnostics, Does.Not.Contain("fedex-replacement-key").And.Not.Contain("fedex-private-secret").And.Not.Contain("987654321"));
        fields = FedExForm(await Get(FedExPath)); fields["Input.ClearApiKey"] = "true";
        using (var saved = await Post(FedExPath, fields)) await AssertRedirect(saved);
        Assert.That(await db.ConfigurationEntries.AsNoTracking().Where(e => e.Id == row.Id).Select(e => e.Value).SingleAsync(), Is.Empty);
        Assert.That(await db.ConfigurationEntries.SingleAsync(e => e.Key == "Unrelated:FedExTest"), Is.Not.Null);
        using var unknown = await client.GetAsync(FedExPath + "/unknown");
        Assert.That(unknown.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    [TestCase("whitespace")]
    [TestCase("too-long")]
    [TestCase("clear-and-replace")]
    public async Task FedEx_invalid_saves_are_atomic_and_never_echo_credentials(string failure)
    {
        await using var source = NpgsqlDataSource.Create(connectionString);
        var settings = new FedExSettingsOperations(source, TimeProvider.System, new EmailActor(), new EmailAccess());
        var before = await settings.Read("Development");
        var fields = FedExForm(await Get(FedExPath));
        fields["Input.ApiKey"] = "do-not-echo-key";
        fields["Input.ApiSecret"] = failure == "whitespace" ? "invalid secret" : failure == "too-long" ? new string('x', 4097) : "do-not-echo-secret";
        if (failure == "clear-and-replace") fields["Input.ClearApiSecret"] = "true";
        using var response = await Post(FedExPath, fields);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await response.Content.ReadAsStringAsync(), Does.Not.Contain("do-not-echo").And.Not.Contain("invalid secret"));
        Assert.That((await settings.Read("Development")).Version, Is.EqualTo(before.Version));
    }

    [Test]
    public async Task FedEx_boundary_checks_permissions_inheritance_stale_versions_noop_and_restore()
    {
        await using var source = NpgsqlDataSource.Create(connectionString);
        var settings = new FedExSettingsOperations(source, TimeProvider.System, new EmailActor(), new EmailAccess());
        var scope = "FedEx-" + Guid.NewGuid().ToString("N");
        await using var db = EmailConfiguration();
        var store = new DerpConfigurationStore(db);
        await store.SetAsync(new(FedExOptions.ApiSecretKey, "global-fedex-secret"));
        var first = await settings.Read(scope);
        Assert.That(first.ApiSecret, Is.EqualTo(new FedExCredentialStatus(true, "")));
        Assert.That(JsonSerializer.Serialize(first), Does.Not.Contain("global-fedex-secret"));
        Assert.ThrowsAsync<UnauthorizedAccessException>(() => new FedExSettingsOperations(source, TimeProvider.System, new EmailActor(), new EmailAccess("ReadConfiguration")).Read(scope));
        Assert.ThrowsAsync<UnauthorizedAccessException>(() => new FedExSettingsOperations(source, TimeProvider.System, new EmailActor(), new EmailAccess("WriteConfiguration")).Save(scope, new() { ExpectedVersion = first.Version }));
        await store.SetAsync(new(FedExOptions.ApiSecretKey, "changed-global-secret"));
        Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => settings.Save(scope, new() { ExpectedVersion = first.Version, ApiKey = "not-written" }));
        Assert.That(await db.ConfigurationEntries.CountAsync(e => e.EnvironmentName == scope), Is.Zero);
        first = await settings.Read(scope);
        await settings.Save(scope, new() { ExpectedVersion = first.Version });
        Assert.That((await settings.Read(scope)).Version, Is.EqualTo(first.Version));
        await settings.Save(scope, new() { ExpectedVersion = first.Version, ClearApiSecret = true });
        var cleared = await settings.Read(scope);
        Assert.That(cleared.ApiSecret, Is.EqualTo(new FedExCredentialStatus(false, scope)));
        await settings.Save(scope, new() { ExpectedVersion = cleared.Version, ClearApiSecret = true });
        Assert.That((await settings.Read(scope)).Version, Is.EqualTo(cleared.Version));
        var row = await db.ConfigurationEntries.SingleAsync(e => e.Key == FedExOptions.ApiSecretKey && e.EnvironmentName == scope);
        row.IsActive = false; row.IsDeleted = true;
        await db.SaveChangesAsync();
        await settings.Save(scope, new() { ExpectedVersion = (await settings.Read(scope)).Version, ApiSecret = "restored-secret" });
        var restored = await db.ConfigurationEntries.IgnoreQueryFilters().AsNoTracking().SingleAsync(e => e.Id == row.Id);
        Assert.That(restored.IsActive && !restored.IsDeleted, Is.True);
        Assert.That(restored.Value, Is.EqualTo("restored-secret"));
        Assert.That(await db.ConfigurationEntries.CountAsync(e => e.EnvironmentName == scope), Is.EqualTo(1));
        Assert.That(await db.ConfigurationEntries.Where(e => e.Key == FedExOptions.ApiSecretKey && e.EnvironmentName == "").Select(e => e.Value).SingleAsync(), Is.EqualTo("changed-global-secret"));
    }

    [Test]
    public async Task FedEx_FDD_records_reviewed_responsibility_without_credentials_or_configuration_changes()
    {
        await using var serviceScope = factory.Services.CreateAsyncScope();
        var design = serviceScope.ServiceProvider.GetRequiredService<FunctionalDesignOperations>();
        var settings = serviceScope.ServiceProvider.GetRequiredService<FedExSettingsOperations>();
        var scope = "FedExFdd-" + Guid.NewGuid().ToString("N");
        var first = await settings.Read(scope);
        await settings.Save(scope, new() { ExpectedVersion = first.Version, ApiSecret = "fdd-must-not-read-this" });
        var before = (await settings.Read(scope)).Version;
        var session = await design.Create(new(Guid.NewGuid(), Guid.NewGuid(), "FedEx sandbox intent", "fedex-sandbox-setup", 1, scope));
        await design.SaveAnswers(session.SessionId, new(Guid.NewGuid(), session.Version,
            [new("sandbox-responsibility", JsonSerializer.SerializeToElement("Shipping owner uses test data only"), true, "Reviewed sandbox responsibility")]));
        var plan = await design.Preview(session.SessionId);
        Assert.That(plan.CanApply, Is.True);
        Assert.That(plan.Changes, Is.Empty);
        Assert.That(JsonSerializer.Serialize(plan), Does.Not.Contain("fdd-must-not-read-this"));
        await design.Apply(session.SessionId, new(Guid.NewGuid(), plan.SessionVersion, plan.Fingerprint));
        Assert.That((await settings.Read(scope)).Version, Is.EqualTo(before));
    }
}
