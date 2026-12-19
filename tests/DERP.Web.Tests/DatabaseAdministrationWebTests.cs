using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using DERP.Abstractions;
using DERP.CLI;
using DERP.DatabaseAdministration;
using DERP.UserInterfaceManagement;
using DERP.Web.Authentication;
using DERP.Web.Widgets.DatabaseAdministration;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace DERP.Web.Tests;

public sealed partial class WebWriteTests
{
    private const string DatabaseUiRoot = "/administration/database";
    private const string DatabaseApiRoot = "/api/database";
    private static readonly JsonSerializerOptions DatabaseJson = new(JsonSerializerDefaults.Web);

    [Test]
    public async Task Database_api_follows_real_bootstrap_and_denies_authenticated_bootstrap_admin_by_default()
    {
        await using var real = RealAuthentication(IPAddress.Loopback);
        using var browser = AnonymousClient(real);
        using (var setup = await browser.GetAsync(DatabaseApiRoot + "/status"))
            await AssertAuthProblem(setup, HttpStatusCode.ServiceUnavailable, "engine_setup_required");
        await InitializeAuthentication(browser);
        using (var noLogin = await browser.GetAsync(DatabaseApiRoot + "/status"))
            await AssertAuthProblem(noLogin, HttpStatusCode.Unauthorized, "login_required");
        using (var signedIn = await SignIn(browser))
            Assert.That(signedIn.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        using (var denied = await browser.GetAsync(DatabaseApiRoot + "/status"))
        {
            await AssertAuthProblem(denied, HttpStatusCode.Forbidden, "database_access_denied");
            Assert.That(denied.Headers.CacheControl?.NoStore, Is.True);
        }
        using var hidden = await browser.GetAsync(DatabaseUiRoot);
        Assert.That(hidden.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That(hidden.Headers.CacheControl?.NoStore, Is.True);
        Assert.That(await hidden.Content.ReadAsStringAsync(),
            Does.Contain("Database Administration access required").And.Contain("database.read-health")
                .And.Contain("dedicated, read-only PostgreSQL monitoring connection")
                .And.Contain("href=\"/administration/database/setup\"").And.Not.Contain("data-widget-key=\"database."));

        using var guide = await browser.GetAsync(DatabaseUiRoot + "/setup");
        Assert.That(guide.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(WebUtility.HtmlDecode(await guide.Content.ReadAsStringAsync()),
            Does.Contain("ConnectionStrings__DerpMonitoring").And.Contain("DatabaseAdministration:Grants")
                .And.Contain("Your signed-in IAM user ID").And.Contain("docs/database-administration.md")
                .And.Contain("CREATE ROLE derp_monitor LOGIN NOSUPERUSER")
                .And.Contain(@"\password derp_monitor").And.Contain("CREATE EXTENSION IF NOT EXISTS pg_stat_statements;")
                .And.Contain("GRANT pg_read_all_stats").And.Contain("__EFMigrationsHistory")
                .And.Contain("Setup checklist").And.Contain("mise run db:monitor"));
        var guideHtml = await guide.Content.ReadAsStringAsync();
        Assert.That(Regex.Matches(guideHtml, "<p data-setup-status=").Count, Is.EqualTo(6));
        Assert.That(guideHtml, Does.Contain("missing database.read-health").And.Not.Contain("data-setup-step="));
        Assert.That(DatabaseBreadcrumb(guideHtml), Does.Contain("System Administration").And.Contain("""aria-current="page">Setup"""));
    }

    [Test]
    public async Task Database_permissions_are_independent_and_monitor_failure_is_not_authentication_failure()
    {
        await using var api = DatabaseFactory("api", null, false, DatabasePermissions.Health);
        using var browser = AnonymousClient(api);
        using (var unavailable = await browser.GetAsync(DatabaseApiRoot + "/status"))
            await AssertAuthProblem(unavailable, HttpStatusCode.ServiceUnavailable, "database_monitor_unconfigured");
        using (var denied = await browser.GetAsync(DatabaseApiRoot + "/activity"))
            await AssertAuthProblem(denied, HttpStatusCode.Forbidden, "database_access_denied");
        using (var noUi = await browser.GetAsync(DatabaseUiRoot))
            Assert.That(noUi.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        using var live = await browser.GetAsync("/livez");
        Assert.That(live.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        await using var combined = DatabaseFactory("ui,api", null, false, DatabasePermissions.Health);
        using var partial = AnonymousClient(combined);
        using var overview = await partial.GetAsync(DatabaseUiRoot);
        Assert.That(overview.StatusCode, Is.EqualTo(HttpStatusCode.ServiceUnavailable));
        var html = await overview.Content.ReadAsStringAsync();
        Assert.That(html, Does.Contain("No dedicated monitor connection").And.Contain("href=\"/administration/database/setup\"")
            .And.Not.Contain("href=\"/administration/database/activity\""));
        var localGuide = await partial.GetStringAsync(DatabaseUiRoot + "/setup");
        Assert.That(localGuide, Does.Contain("No monitoring connection is configured on this host")
            .And.Contain("your current account can open Database Overview"));
        Assert.That(localGuide, Does.Contain("database-setup.css").And.Contain("using the runtime connection"));
        Assert.That(localGuide, Does.Match("""<details[^>]*data-setup-card="connection"[^>]*data-state="needed"[^>]*\sopen(?:=|\s|>)"""));
        var done = Regex.Match(localGuide, """<details[^>]*data-setup-card="derp-grants"[^>]*>""").Value;
        Assert.That(done, Does.Contain("data-state=\"done\"").And.Not.Contain(" open"));
        using var remote = combined.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://erp.example") });
        var remoteGuide = await remote.GetStringAsync(DatabaseUiRoot + "/setup");
        Assert.That(remoteGuide, Does.Contain("Database checks are shown only for signed-in localhost requests.")
            .And.Not.Contain("no monitoring connection is configured on this host").And.Not.Contain("using the runtime connection"));
        await LayoutToken(partial);
        using var resolve = await partial.PostAsJsonAsync("/api/ui/capabilities/resolve",
            new { screen = DatabaseScreens.Session, context = new { identity = "123-456" } });
        Assert.That(resolve.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    [Test]
    public async Task Administration_hub_links_to_authorized_platform_workspaces()
    {
        await using (var runtimeSource = NpgsqlDataSource.Create(connectionString))
            await new DERP.RuntimeManagement.RuntimeHeartbeat(runtimeSource).Record("hub-test-runtime", "test-host", "1", new HashSet<string>(["events"]), default);
        await using var allowed = DatabaseFactory("ui,api", null, false, DatabasePermissions.Health);
        using var client = AnonymousClient(allowed);
        using var response = await client.GetAsync("/administration/");
        var html = await response.Content.ReadAsStringAsync();
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(response.Headers.CacheControl?.NoStore, Is.True);
        Assert.That(html, Does.Contain("System Administration").And.Contain("Events Administration").And.Contain("Job Administration")
            .And.Contain("No dedicated monitor connection").And.Contain("Published events").And.Contain("recent results")
            .And.Contain("href=\"/administration/database\"").And.Contain("href=\"/administration/events\"")
            .And.Contain("href=\"/administration/jobs\"").And.Contain("href=\"/administration/jobs/schedules\""));
        var runtime = Regex.Match(html, """<section class="administration-overview__card">\s*<h2>Runtime</h2>.*?</section>""", RegexOptions.Singleline).Value;
        Assert.That(runtime, Does.Contain("Latest instance heartbeat").And.Contain("process presence, not readiness")
            .And.Contain("href=\"/administration/runtime\"").And.Contain("href=\"/administration/runtime/diagnostics\"")
            .And.Not.Contain("Scheduled jobs"));

        await using var restricted = allowed.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            services.AddScoped<IOperationAuthorizer, PlatformDeniedAuthorizer>()));
        using var restrictedClient = AnonymousClient(restricted);
        restrictedClient.DefaultRequestHeaders.Add("Cookie", "derp.workspace-role=administrator");
        var visible = await restrictedClient.GetStringAsync("/administration/");
        Assert.That(visible, Does.Contain("Database setup guide").And.Not.Contain("Published events")
            .And.Not.Contain("Latest visible execution").And.Not.Contain(">Database overview</a>")
            .And.Not.Contain("<h2>Runtime</h2>").And.Not.Contain("Latest instance heartbeat"));
        using var diagnostics = await restrictedClient.GetAsync(DatabaseApiRoot + "/status");
        await AssertAuthProblem(diagnostics, HttpStatusCode.Forbidden, "database_access_denied");
    }

    private sealed class PlatformDeniedAuthorizer : IOperationAuthorizer
    {
        public Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken ct = default) =>
            Task.FromResult(!new[] { "database.", "events.", "runtime.", "scheduling." }.Any(prefix => operation.StartsWith(prefix, StringComparison.Ordinal)));
    }

    [Test]
    public async Task Database_live_dashboards_render_and_navigate_with_shared_UI_API_CLI_data()
    {
        await using var target = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(connectionString)
        { ApplicationName = "derp/tests" }.ConnectionString);
        await target.OpenAsync();
        await using (var preload = new NpgsqlCommand("SHOW shared_preload_libraries", target))
            if (!(await preload.ExecuteScalarAsync() as string ?? "").Contains("pg_stat_statements", StringComparison.Ordinal))
                Assert.Ignore("Run this test with pg_stat_statements preloaded.");
        await using (var seed = new NpgsqlCommand("""
            CREATE EXTENSION IF NOT EXISTS pg_stat_statements;
            CREATE TABLE public.dba_web_test (id int);
            SELECT count(*) AS "<dba_web_marker>" FROM public.dba_web_test;
            """, target))
            await seed.ExecuteNonQueryAsync();

        await using var web = DatabaseFactory("ui,api", connectionString, true, DatabasePermissions.All.ToArray());
        using var browser = AnonymousClient(web);
        var hub = await browser.GetStringAsync("/administration/");
        Assert.That(hub, Does.Contain("Connected").And.Contain("Database size"));
        var setup = await browser.GetStringAsync(DatabaseUiRoot + "/setup");
        Assert.That(setup, Does.Contain("The configured monitor connected").And.Contain("pg_stat_statements is operational")
            .And.Contain($"<code>{target.Database}</code></strong> using the monitoring connection"));
        var optionalDone = Regex.Match(setup, """<details[^>]*data-setup-card="statements"[^>]*>""").Value;
        Assert.That(optionalDone, Does.Contain("data-state=\"done\"").And.Not.Contain(" open"));
        var paths = new[] { "", "/activity", "/queries", "/locks", "/storage", "/migrations", "/extensions" };
        foreach (var path in paths)
        {
            using var response = await browser.GetAsync(DatabaseUiRoot + path);
            var html = await response.Content.ReadAsStringAsync();
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), DatabaseUiRoot + path + " " + html[..Math.Min(250, html.Length)]);
            Assert.That(response.Headers.CacheControl?.NoStore, Is.True);
            var tabs = DatabaseTabs(html);
            Assert.That(tabs, Does.Contain("class=\"entity-tabs\"").And.Not.Contain("<ul"));
            Assert.That(Regex.Matches(tabs, "aria-current=\"page\"").Count, Is.EqualTo(1));
            Assert.That(tabs, Does.Match($"""<a(?=[^>]*aria-current="page")(?=[^>]*href="{DatabaseUiRoot}{Regex.Escape(path)}")[^>]*>"""));
            var breadcrumb = DatabaseBreadcrumb(html);
            Assert.That(breadcrumb, Does.Contain("System Administration").And.Contain("Database Administration"));
            if (path == "/extensions") Assert.That(breadcrumb, Does.Contain("""aria-current="page">Extensions"""));
            if (path == "")
            {
                Assert.That(html, Does.Contain("database-overview.css").And.Contain("Sessions waiting on locks").And.Contain("Server uptime"));
                Assert.That(html, Does.Contain("/ui/screens/database.overview/layout").And.Not.Contain("Customize overview"));
                Assert.That(Regex.Matches(html, "class=\"database-metric-card__value\"").Count, Is.EqualTo(6));
            }
            Assert.That(html, Does.Contain("data-widget-key=\"database."));
            Assert.That(html, Does.Not.Contain("<dba_web_marker>").And.Not.Contain("&lt;dba_web_marker&gt;"));
        }

        var sessionList = await DatabaseApi<ActivitySnapshot>(browser, "/activity");
        var session = sessionList.Sessions.Rows.Single(row => row.Pid == target.ProcessID);
        Assert.That(session.HostRole, Is.EqualTo("derp/tests"));
        var activity = await browser.GetStringAsync(DatabaseUiRoot + "/activity");
        Assert.That(activity, Does.Contain($"href=\"{DatabaseUiRoot}/activity/{session.Key}\""));
        var sessionHtml = await browser.GetStringAsync(DatabaseUiRoot + "/activity/" + session.Key);
        Assert.That(sessionHtml, Does.Contain("Blocking sessions").And.Contain(target.ProcessID.ToString()));
        Assert.That(DatabaseBreadcrumb(sessionHtml), Does.Contain($"href=\"{DatabaseUiRoot}/activity\">Activity</a>")
            .And.Contain("""aria-current="page">Session Detail"""));
        Assert.That(DatabaseTabs(sessionHtml), Does.Match($"""<a(?=[^>]*aria-current="location")(?=[^>]*href="{DatabaseUiRoot}/activity")[^>]*>"""));

        await using var identity = new NpgsqlCommand("""
            SELECT userid::text || '_' || queryid::text || '_' || toplevel::int::text
            FROM public.pg_stat_statements(true) WHERE dbid = (SELECT oid FROM pg_database WHERE datname = current_database())
              AND query LIKE 'SELECT count(*) AS "<dba_web_marker>"%' LIMIT 1
            """, target);
        var statementKey = (string)(await identity.ExecuteScalarAsync())!;
        Assert.That(statementKey, Is.Not.Empty);
        Assert.That((await DatabaseApi<StatementDetails>(browser, "/queries/" + statementKey)).StatementText, Is.Null);
        Assert.That((await DatabaseApi<StatementDetails>(browser, "/queries/" + statementKey + "?includeText=true")).StatementText,
            Does.Contain("<dba_web_marker>"));
        var sqlHtml = await browser.GetStringAsync(DatabaseUiRoot + "/queries/" + statementKey + "?includeText=true");
        Assert.That(sqlHtml, Does.Contain("&lt;dba_web_marker&gt;").And.Not.Contain("<dba_web_marker>"));
        using (var unknown = await browser.GetAsync(DatabaseApiRoot + "/queries/4294967295_-9223372036854775808_1"))
            await AssertAuthProblem(unknown, HttpStatusCode.NotFound, "database_identity_not_found");
        using (var badSort = await browser.GetAsync(DatabaseApiRoot + "/queries?sort=not-a-ranking"))
            await AssertAuthProblem(badSort, HttpStatusCode.BadRequest, "database_invalid_input");
        using (var missing = await browser.GetAsync(DatabaseUiRoot + "/activity/2147483647-1"))
            Assert.That(missing.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));

        var table = (await DatabaseApi<DiagnosticPage<TableSummary>>(browser, "/storage/tables?schema=public"))
            .Rows.Single(r => r.Name == "dba_web_test");
        var storage = await browser.GetStringAsync(DatabaseUiRoot + "/storage?schema=public");
        Assert.That(storage, Does.Contain($"href=\"{DatabaseUiRoot}/storage/tables/{table.Key}\""));
        var relationHtml = await browser.GetStringAsync(DatabaseUiRoot + "/storage/tables/" + table.Key);
        Assert.That(relationHtml, Does.Contain("public.dba_web_test").And.Contain("Transaction ID age"));

        await LayoutToken(browser);
        using (var address = await browser.PostAsJsonAsync("/api/ui/capabilities/resolve",
            new { screen = DatabaseScreens.Table, context = new { identity = table.Key } }))
        {
            Assert.That(address.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(await address.Content.ReadAsStringAsync(), Does.Contain(DatabaseUiRoot + "/storage/tables/" + table.Key));
        }
        using (var request = await browser.PutAsJsonAsync("/api/ui/layouts/" + Guid.NewGuid(),
            new SaveScreenLayout(DatabaseScreens.Overview, "DBA compact", true, null,
                [LayoutPlacement("database.transaction-counters", 0), LayoutPlacement("database.connection-status", 20)])))
            Assert.That(request.StatusCode, Is.EqualTo(HttpStatusCode.OK), await request.Content.ReadAsStringAsync());
        var customized = await browser.GetStringAsync(DatabaseUiRoot);
        Assert.That(customized.IndexOf("data-widget-key=\"database.transaction-counters\"", StringComparison.Ordinal),
            Is.GreaterThanOrEqualTo(0).And.LessThan(customized.IndexOf("data-widget-key=\"database.connection-status\"", StringComparison.Ordinal)));
        Assert.That(customized, Does.Not.Contain("data-widget-key=\"database.cache-hit-ratio\""));
        Assert.That(Regex.Matches(customized, "class=\"database-metric-card__value\"").Count, Is.EqualTo(2));

        var api = await DatabaseApi<DatabaseStatus>(browser, "/status");
        var original = Environment.GetEnvironmentVariable("ConnectionStrings__DerpMonitoring");
        try
        {
            Environment.SetEnvironmentVariable("ConnectionStrings__DerpMonitoring", connectionString);
            using var output = new StringWriter();
            using var error = new StringWriter();
            Assert.That(await new CliApp(TextReader.Null, output, error).RunAsync(["database", "status", "--json"]), Is.Zero, error.ToString());
            var cli = JsonSerializer.Deserialize<DatabaseStatus>(output.ToString(), DatabaseJson)!;
            Assert.That(cli.Sample.Database, Is.EqualTo(api.Sample.Database));
            Assert.That(cli.Server.MaxConnections, Is.EqualTo(api.Server.MaxConnections));
            Assert.That(WebUtility.HtmlDecode(customized), Does.Contain(api.Sample.Database).And.Contain(api.Server.Version));
        }
        finally { Environment.SetEnvironmentVariable("ConnectionStrings__DerpMonitoring", original); }

        await using var onlyUi = DatabaseFactory("ui", connectionString, false, DatabasePermissions.Health);
        using var uiBrowser = AnonymousClient(onlyUi);
        Assert.That(await uiBrowser.GetStringAsync(DatabaseUiRoot), Does.Contain("Database Overview"));
        using var noApi = await uiBrowser.GetAsync(DatabaseApiRoot + "/status");
        Assert.That(noApi.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That(Regex.Matches(customized, "data-widget-key=\"database\\.").Count, Is.EqualTo(2));
    }

    private static string DatabaseBreadcrumb(string html) =>
        Regex.Match(html, """<nav[^>]*aria-label="Breadcrumb"[^>]*>.*?</nav>""", RegexOptions.Singleline).Value;

    private static string DatabaseTabs(string html) =>
        Regex.Match(html, """<nav[^>]*aria-label="Database Administration"[^>]*>.*?</nav>""", RegexOptions.Singleline).Value;

    private async Task<T> DatabaseApi<T>(HttpClient browser, string path)
    {
        using var response = await browser.GetAsync(DatabaseApiRoot + path);
        var payload = await response.Content.ReadAsStringAsync();
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), payload);
        using var json = JsonDocument.Parse(payload);
        return json.RootElement.GetProperty("data").Deserialize<T>(DatabaseJson)!;
    }

    private WebApplicationFactory<Program> DatabaseFactory(string roles, string? monitor, bool enableText, params string[] permissions) =>
        new DerpWebApiTests.DerpWebApplicationFactory(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Derp"] = connectionString, ["Runtime:Roles"] = roles, ["Test:PersistedWorkspaceNavigation"] = "true"
        }).WithWebHostBuilder(builder => builder.ConfigureServices(services =>
        {
            var grants = new ConfigurationBuilder().AddInMemoryCollection(permissions.Select((permission, index) =>
                KeyValuePair.Create<string, string?>($"DatabaseAdministration:Grants:{FixtureAuthentication.ActorId}:{index}", permission))).Build();
            services.AddSingleton(DatabaseOperatorGrants.Read(grants));
            services.AddSingleton(new DatabaseMonitoringOptions(monitor, enableText));
            services.AddScoped<IOperationAuthorizer, AuthenticatedWorkbenchAuthorizer>();
        }));
}
