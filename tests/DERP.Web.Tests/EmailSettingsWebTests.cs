using System.Net;
using DERP.Abstractions;
using DERP.Configuration;
using DERP.Email;
using DERP.FunctionalDesign;
using DERP.Migrations;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace DERP.Web.Tests;

public sealed partial class WebWriteTests
{
    private const string EmailPath = "/settings/email";

    private ConfigurationDbContext EmailConfiguration() => new(ModuleContexts.Options<ConfigurationDbContext>("configuration", connectionString));
    private static Dictionary<string, string> EmailForm(string html, string provider, string directory = "") => new()
    {
        ["Input.ExpectedVersion"] = Hidden(html, "Input.ExpectedVersion"), ["Input.Provider"] = provider, ["Input.Directory"] = directory
    };

    [Test]
    public async Task Email_settings_screen_saves_audited_scoped_values_and_preserves_inactive_directory()
    {
        await using var db = EmailConfiguration();
        var store = new DerpConfigurationStore(db);
        await store.SetManyAsync([
            new("Email:Provider", "null", "Development"),
            new("Email:Directory", "/tmp/previous-email", "Development", "text/plain", "Preserve this description"),
            new("Email:Provider", "null", "OtherEmailEnvironment"),
            new("Unrelated:EmailSettingsTest", "keep", "Development")
        ]);
        var directory = Path.Combine(Path.GetTempPath(), "derp-email-screen-" + Guid.NewGuid().ToString("N"));
        var html = await Get(EmailPath);
        Assert.That(html, Does.Contain("Email settings").And.Contain("Development").And.Contain("Send test email"));
        Assert.That(html, Does.Contain("autocomplete=\"off\""));
        Assert.That(await Get("/settings"), Does.Contain("href=\"/settings/email\""));
        using (var noCsrf = await client.PostAsync(EmailPath, new FormUrlEncodedContent(EmailForm(html, "filesystem", directory))))
            Assert.That(noCsrf.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        using (var saved = await Post(EmailPath, EmailForm(html, "filesystem", directory))) await AssertRedirect(saved);
        Assert.That(await Get(EmailPath), Does.Contain("Email settings saved"));
        var entries = await db.ConfigurationEntries.AsNoTracking().Where(e => e.EnvironmentName == "Development").ToListAsync();
        var path = entries.Single(e => e.Key == "Email:Directory");
        Assert.That(path.Value, Is.EqualTo(directory));
        Assert.That(path.Description, Is.EqualTo("Preserve this description"));
        Assert.That(path.ModifiedBy, Is.EqualTo(FixtureAuthentication.ActorId));
        Assert.That(entries.Single(e => e.Key == "Email:Provider").Value, Is.EqualTo("filesystem"));
        Assert.That(entries.Single(e => e.Key == "Unrelated:EmailSettingsTest").Value, Is.EqualTo("keep"));
        Assert.That(await db.ConfigurationEntries.AsNoTracking().Where(e => e.EnvironmentName == "OtherEmailEnvironment").Select(e => e.Value).SingleAsync(), Is.EqualTo("null"));
        Assert.That(Directory.Exists(directory), Is.False);

        using (var stale = await Post(EmailPath, EmailForm(html, "null")))
            Assert.That(stale.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        html = await Get(EmailPath);
        using (var disabled = await Post(EmailPath, EmailForm(html, "null", "ignored relative path"))) await AssertRedirect(disabled);
        Assert.That(await db.ConfigurationEntries.AsNoTracking().Where(e => e.EnvironmentName == "Development" && e.Key == "Email:Directory").Select(e => e.Value).SingleAsync(), Is.EqualTo(directory));
    }

    [TestCase("filesystem", "relative/directory")]
    [TestCase("filesystem", "")]
    [TestCase("smtp", "/tmp/email")]
    [TestCase("invented", "/tmp/email")]
    public async Task Email_settings_screen_rejects_invalid_or_unavailable_options_without_partial_writes(string provider, string directory)
    {
        await using var db = EmailConfiguration();
        var store = new DerpConfigurationStore(db);
        await store.SetManyAsync([new("Email:Provider", "null", "Development"), new("Email:Directory", "/tmp/valid", "Development")]);
        var html = await Get(EmailPath);
        var before = await db.ConfigurationEntries.AsNoTracking().Where(e => e.EnvironmentName == "Development" && e.Key.StartsWith("Email:"))
            .OrderBy(e => e.Key).Select(e => e.Version).ToArrayAsync();
        using var invalid = await Post(EmailPath, EmailForm(html, provider, directory));
        Assert.That(invalid.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await invalid.Content.ReadAsStringAsync(), Does.Contain("Email:"));
        Assert.That(await db.ConfigurationEntries.AsNoTracking().Where(e => e.EnvironmentName == "Development" && e.Key.StartsWith("Email:"))
            .OrderBy(e => e.Key).Select(e => e.Version).ToArrayAsync(), Is.EqualTo(before));
    }

    [Test]
    public async Task SMTP_credentials_are_write_only_preserved_and_explicitly_cleared()
    {
        await using var source = NpgsqlDataSource.Create(connectionString);
        var settings = new EmailSettingsOperations(source, TimeProvider.System, new EmailActor(), new EmailAccess());
        var first = await settings.Read("Development");
        var smtp = new SmtpOptions { Host = "smtp.example.com", From = "sender@example.com", Authentication = "password", UserName = "smtp-user", Password = "smtp-secret-do-not-render" };
        await settings.Save("Development", new(first.Version, "smtp", null, smtp));
        var saved = await settings.Read("Development");
        Assert.That(saved.PasswordConfigured, Is.True);
        Assert.That(saved.Smtp.Password, Is.Empty);
        Assert.That(System.Text.Json.JsonSerializer.Serialize(saved), Does.Not.Contain("smtp-secret-do-not-render"));
        var html = await Get(EmailPath);
        Assert.That(html, Does.Contain("Password is configured").And.Not.Contain("smtp-secret-do-not-render"));
        smtp.Password = "";
        await settings.Save("Development", new(saved.Version, "smtp", null, smtp));
        Assert.That((await settings.Read("Development")).Version, Is.EqualTo(saved.Version));
        smtp.Authentication = "none";
        await settings.Save("Development", new(saved.Version, "smtp", null, smtp, true));
        Assert.That((await settings.Read("Development")).PasswordConfigured, Is.False);
    }

    [Test]
    public async Task Test_email_reads_fresh_saved_configuration_and_preserves_later_overrides()
    {
        await using var source = NpgsqlDataSource.Create(connectionString);
        var settings = new EmailSettingsOperations(source, TimeProvider.System, new EmailActor(), new EmailAccess());
        var config = new Microsoft.Extensions.Configuration.ConfigurationBuilder().Add(new DatabaseConfigurationSource
        { ConnectionString = connectionString, EnvironmentName = "Development", Optional = false, ReloadOnChange = false }).Build();
        using var lifetime = config as IDisposable;
        var first = await settings.Read("Development");
        var listener = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
        listener.Start(); var port = ((IPEndPoint)listener.LocalEndpoint).Port; listener.Stop();
        var smtp = new SmtpOptions { Host = "127.0.0.1", Port = port, Security = "tls", From = "sender@example.com", TimeoutSeconds = 1 };
        await settings.Save("Development", new(first.Version, "smtp", null, smtp));
        var saved = await settings.Read("Development");
        // The configuration provider is still at the pre-save snapshot. A transport error proves fresh SMTP selection.
        Assert.ThrowsAsync<EmailDeliveryException>(() => settings.SendTest("Development", saved.Version, "to@example.com", config));
        var overridden = new Microsoft.Extensions.Configuration.ConfigurationBuilder().Add(new DatabaseConfigurationSource
        { ConnectionString = connectionString, EnvironmentName = "Development", Optional = false, ReloadOnChange = false })
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Email:Smtp:Host"] = "invalid/override" }).Build();
        using var overrideLifetime = overridden as IDisposable;
        Assert.ThrowsAsync<InvalidOperationException>(() => settings.SendTest("Development", saved.Version, "to@example.com", overridden));
    }

    [Test]
    public async Task SMTP_password_inheritance_is_preserved_until_explicitly_cleared()
    {
        await using var db = EmailConfiguration();
        await new DerpConfigurationStore(db).SetAsync(new("Email:Smtp:Password", "global-secret"));
        await using var source = NpgsqlDataSource.Create(connectionString);
        var settings = new EmailSettingsOperations(source, TimeProvider.System, new EmailActor(), new EmailAccess());
        var first = await settings.Read("Development");
        var smtp = new SmtpOptions { Host = "smtp.example.com", From = "sender@example.com", Authentication = "password", UserName = "smtp-user" };
        await settings.Save("Development", new(first.Version, "smtp", null, smtp));
        var saved = await settings.Read("Development");
        Assert.That(saved.PasswordConfigured, Is.True);
        Assert.That(saved.PasswordSourceEnvironment, Is.EqualTo(""));
        Assert.That(await db.ConfigurationEntries.CountAsync(e => e.Key == "Email:Smtp:Password" && e.EnvironmentName == "Development"), Is.Zero);
        Assert.ThrowsAsync<InvalidOperationException>(() => settings.Save("Development", new(saved.Version, "smtp", null, smtp, true)));
        smtp.Authentication = "none";
        await settings.Save("Development", new(saved.Version, "smtp", null, smtp, true));
        Assert.That((await settings.Read("Development")).PasswordConfigured, Is.False);
    }

    [Test]
    public async Task SMTP_screen_saves_a_TLS_relay_with_blank_credentials_without_sending()
    {
        var html = await Get(EmailPath);
        var form = EmailForm(html, "smtp");
        form["Input.Smtp.Host"] = "smtp.example.com";
        form["Input.Smtp.Port"] = "587";
        form["Input.Smtp.Security"] = "starttls";
        form["Input.Smtp.Authentication"] = "none";
        form["Input.Smtp.UserName"] = "";
        form["Input.Smtp.Password"] = "";
        form["Input.Smtp.From"] = "sender@example.com";
        form["Input.Smtp.TimeoutSeconds"] = "30";
        using var saved = await Post(EmailPath, form);
        await AssertRedirect(saved);
        Assert.That(await Get(EmailPath), Does.Contain("smtp.example.com").And.Contain("Password is not configured"));
        await using var db = EmailConfiguration();
        Assert.That(await db.ConfigurationEntries.SingleAsync(e => e.Key == "Email:Smtp:UserName" && e.EnvironmentName == "Development"), Has.Property("Value").EqualTo(""));
    }

    [Test]
    public async Task SMTP_failed_save_does_not_redisplay_the_submitted_password()
    {
        var html = await Get(EmailPath);
        var form = EmailForm(html, "smtp");
        form["Input.Smtp.Password"] = "submitted-secret-never-render";
        form["Input.Smtp.Host"] = "invalid/host";
        using var response = await Post(EmailPath, form);
        Assert.That(await response.Content.ReadAsStringAsync(), Does.Not.Contain("submitted-secret-never-render"));
    }

    [Test]
    public async Task Test_email_requires_saved_SMTP_settings_permissions_version_and_CSRF()
    {
        await using var source = NpgsqlDataSource.Create(connectionString);
        var settings = new EmailSettingsOperations(source, TimeProvider.System, new EmailActor(), new EmailAccess());
        var config = new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build();
        var first = await settings.Read("Development");
        var noWrite = new EmailSettingsOperations(source, TimeProvider.System, new EmailActor(), new EmailAccess("WriteConfiguration"));
        Assert.ThrowsAsync<UnauthorizedAccessException>(() => noWrite.SendTest("Development", first.Version, "to@example.com", config));
        Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => settings.SendTest("Development", "stale", "to@example.com", config));
        Assert.ThrowsAsync<InvalidOperationException>(() => settings.SendTest("Development", first.Version, "to@example.com", config));
        var html = await Get(EmailPath);
        using var noCsrf = await client.PostAsync(EmailPath + "?handler=Test", new FormUrlEncodedContent(new Dictionary<string, string>
        { ["Input.ExpectedVersion"] = Hidden(html, "Input.ExpectedVersion"), ["TestRecipient"] = "to@example.com" }));
        Assert.That(noCsrf.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        for (var i = 0; i < 4; i++)
        {
            using var failed = await Post(EmailPath + "?handler=Test", new Dictionary<string, string>
            { ["Input.ExpectedVersion"] = Hidden(html, "Input.ExpectedVersion"), ["TestRecipient"] = "to@example.com" });
            Assert.That(failed.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        }
        using var limited = await Post(EmailPath + "?handler=Test", new Dictionary<string, string>
        { ["Input.ExpectedVersion"] = Hidden(html, "Input.ExpectedVersion"), ["TestRecipient"] = "to@example.com" });
        Assert.That(limited.StatusCode, Is.EqualTo(HttpStatusCode.TooManyRequests));
        Assert.That(limited.Content.Headers.ContentType!.MediaType, Is.EqualTo("application/problem+json"));
        Assert.That(await limited.Content.ReadAsStringAsync(), Does.Contain("email_test_rate_limited"));
    }

    private sealed class EmailActor : ICurrentActor { public string ActorId => "email-settings-test"; }
    private sealed class EmailAccess(string? deny = null) : IOperationAuthorizer
    {
        public Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken cancellationToken = default) =>
            Task.FromResult(operation != deny);
    }

    [Test]
    public async Task Email_settings_boundary_checks_permissions_inherited_values_and_global_concurrency()
    {
        await using var source = NpgsqlDataSource.Create(connectionString);
        var settings = new EmailSettingsOperations(source, TimeProvider.System, new EmailActor(), new EmailAccess());
        var scope = "EmailScope-" + Guid.NewGuid().ToString("N");
        await using var db = EmailConfiguration();
        var store = new DerpConfigurationStore(db);
        await store.SetManyAsync([new("Email:Provider", "null"), new("Email:Directory", "/tmp/global-email")]);
        var first = await settings.Read(scope);
        Assert.That(first.Provider.SourceEnvironment, Is.EqualTo(""));
        Assert.That(first.Directory.Value, Is.EqualTo("/tmp/global-email"));
        await store.SetAsync(new("Email:Directory", "/tmp/changed-global"));
        Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => settings.Save(scope, new(first.Version, "filesystem", "/tmp/override")));
        Assert.That(await db.ConfigurationEntries.CountAsync(e => e.EnvironmentName == scope), Is.Zero);
        first = await settings.Read(scope);
        var request = new SaveEmailSettings(first.Version, "filesystem", "/tmp/override");
        Assert.ThrowsAsync<UnauthorizedAccessException>(() => new EmailSettingsOperations(source, TimeProvider.System, new EmailActor(), new EmailAccess("ReadConfiguration")).Read(scope));
        Assert.ThrowsAsync<UnauthorizedAccessException>(() => new EmailSettingsOperations(source, TimeProvider.System, new EmailActor(), new EmailAccess("WriteConfiguration")).Save(scope, request));
        await settings.Save(scope, request);
        var saved = await settings.Read(scope);
        Assert.That(saved.Provider.SourceEnvironment, Is.EqualTo(scope));
        Assert.That(saved.Directory.Value, Is.EqualTo("/tmp/override"));
        // A no-op save does not churn versions.
        await settings.Save(scope, new(saved.Version, saved.Provider.Value, saved.Directory.Value));
        Assert.That((await settings.Read(scope)).Version, Is.EqualTo(saved.Version));
    }

    [Test]
    public async Task Email_settings_screen_and_FDD_use_the_same_values_and_reject_each_others_stale_plans()
    {
        var scope = "EmailFdd-" + Guid.NewGuid().ToString("N");
        await using var serviceScope = factory.Services.CreateAsyncScope();
        var design = serviceScope.ServiceProvider.GetRequiredService<FunctionalDesignOperations>();
        var settings = serviceScope.ServiceProvider.GetRequiredService<EmailSettingsOperations>();
        var interview = await design.Create(new(Guid.NewGuid(), Guid.NewGuid(), "Email maintenance compatibility", "email-sending", 1, scope));
        await design.SaveAnswers(interview.SessionId, new(Guid.NewGuid(), interview.Version,
            [new("email-provider", System.Text.Json.JsonSerializer.SerializeToElement("null"))]));
        var plan = await design.Preview(interview.SessionId);
        var initial = await settings.Read(scope);
        await settings.Save(scope, new(initial.Version, "filesystem", "/tmp/shared-email"));
        Assert.ThrowsAsync<OperationBlockedException>(() => design.Apply(interview.SessionId, new(Guid.NewGuid(), plan.SessionVersion, plan.Fingerprint)));
        var beforeFdd = await settings.Read(scope);
        plan = await design.Preview(interview.SessionId);
        await design.Apply(interview.SessionId, new(Guid.NewGuid(), plan.SessionVersion, plan.Fingerprint));
        Assert.That((await settings.Read(scope)).Provider.Value, Is.EqualTo("null"));
        Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => settings.Save(scope, new(beforeFdd.Version, "filesystem", "/tmp/stale")));
    }
}
