using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DERP.Abstractions.Scheduling;
using DERP.CLI;
using DERP.Migrations;
using DERP.Scheduling;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DERP.Web.Tests;

[NonParallelizable]
public sealed class RuntimeAdministrationTests
{
    [Test]
    public async Task Split_UI_API_and_CLI_share_durable_intent_and_render_admin_widgets_without_running_jobs()
    {
        await InDatabase(async connection =>
        {
            await using var api = Factory(connection,"api"); using var client = api.CreateClient();
            using (var tokens = await client.GetFromJsonAsync<JsonDocument>("/api/antiforgery"))
                client.DefaultRequestHeaders.Add("X-CSRF-TOKEN",tokens!.RootElement.GetProperty("data").GetProperty("requestToken").GetString());
            await using var ui=Factory(connection,"ui"); using var browser=ui.CreateClient();
            foreach (var (path, heading) in new[]
            {
                ("/administration/jobs", "No recent executions to show"),
                ("/administration/jobs/schedules", "No schedules to show"),
                ("/administration/jobs/executions", "No job executions to show"),
                ("/administration/jobs/definitions?offset=100000", "No definitions on this page")
            })
            {
                var main = (await browser.GetStringAsync(path)).Split("<main", 2)[1].Split("</main>", 2)[0];
                Assert.That(main, Does.Contain(heading).And.Not.Contain("<table").And.Not.Contain("rel=\"next\""), path);
                if (path is "/administration/jobs" or "/administration/jobs/schedules")
                    Assert.That(main, Does.Contain("class=\"button\" href=\"/administration/jobs/schedules/new\">Create schedule"), path);
            }

            var id=Guid.NewGuid();
            var request=new SaveJobSchedule(id,"scheduling.diagnostic","Diagnostic schedule","0 0/15 * * * ?","UTC",false,null,JsonSerializer.SerializeToElement(new {}));
            using var created=await client.PostAsJsonAsync("/api/jobs/schedules",request);
            Assert.That(created.StatusCode,Is.EqualTo(HttpStatusCode.Created),await created.Content.ReadAsStringAsync());
            var run=new RunJobSchedule(id,Guid.NewGuid());
            using var accepted=await client.PostAsJsonAsync($"/api/jobs/schedules/{id}/run",run);
            Assert.That(accepted.StatusCode,Is.EqualTo(HttpStatusCode.Accepted),await accepted.Content.ReadAsStringAsync());
            var receipt=await Receipt(accepted);
            using var replay=await client.PostAsJsonAsync($"/api/jobs/schedules/{id}/run",run);
            Assert.That((await Receipt(replay)).ExecutionId,Is.EqualTo(receipt.ExecutionId));
            using var history=await client.GetAsync($"/api/jobs/executions/{receipt.ExecutionId}");
            var raw=await history.Content.ReadAsStringAsync();
            Assert.That(raw,Does.Not.Contain("executionToken").And.Not.Contain("quartzFireInstanceId").And.Not.Contain("requestFingerprint"));
            var snapshot=JsonSerializer.Deserialize<ExecutionSnapshot>(JsonDocument.Parse(raw).RootElement.GetProperty("data"),new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
            Assert.That(snapshot.Status,Is.EqualTo(JobExecutionStatus.Pending));
            Assert.That((await client.GetAsync("/administration/runtime")).StatusCode,Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That((await client.GetAsync("/api/jobs/schedules/"+Guid.NewGuid())).StatusCode,Is.EqualTo(HttpStatusCode.NotFound));
            var updated=request with { ExpectedRevision=Guid.NewGuid(),Name="Stale update" };
            Assert.That((await client.PutAsJsonAsync($"/api/jobs/schedules/{id}",updated)).StatusCode,Is.EqualTo(HttpStatusCode.Conflict));

            Assert.That(await browser.GetStringAsync("/administration/jobs/executions?limit=1"),
                Does.Contain("Execution history").And.Not.Contain("rel=\"next\""), "Exactly one full page has no successor.");
            var unmatched = await browser.GetStringAsync("/administration/jobs/schedules?jobKey=unknown");
            Assert.That(unmatched, Does.Contain("No schedules found for this job").And.Not.Contain("rel=\"next\""));
            foreach (var (path, section) in new (string Path, string? Section)[]
            {
                ("/administration/runtime", null),
                ("/administration/runtime/diagnostics", null),
                ("/administration/jobs", ""),
                ("/administration/jobs/schedules", "schedules"),
                ("/administration/jobs/executions", "executions"),
                ($"/administration/jobs/schedules/{id}", "schedules"),
                ($"/administration/jobs/schedules/{id}/edit", "schedules"),
                ($"/administration/jobs/executions/{receipt.ExecutionId}", "executions"),
                ("/administration/jobs/definitions", "definitions"),
                ("/administration/jobs/definitions/scheduling.diagnostic", "definitions"),
                ("/administration/jobs/schedules/new", "schedules")
            })
            {
                using var page=await browser.GetAsync(path);
                var body=await page.Content.ReadAsStringAsync();
                Assert.That(page.StatusCode,Is.EqualTo(HttpStatusCode.OK),path+" "+body);
                var breadcrumb=body.Split("class=\"entity-breadcrumb\"",2)[1].Split("</nav>",2)[0];
                Assert.That(breadcrumb,Does.Contain("href=\"/administration\"").And.Contain("aria-current=\"page\""),path);
                if (section is null)
                {
                    if (path != "/administration/runtime")
                        Assert.That(breadcrumb,Does.Contain("href=\"/administration/runtime\""),path);
                    continue;
                }
                Assert.That(breadcrumb, Does.Not.Contain("/administration/runtime"), path);
                if (section.Length != 0)
                    Assert.That(breadcrumb, Does.Contain("href=\"/administration/jobs\""), path);

                var tabs = body.Split("aria-label=\"Job administration pages\"", 2)[1].Split("</nav>", 2)[0];
                foreach (var sibling in new[] { "", "/definitions", "/schedules", "/executions" })
                    Assert.That(tabs, Does.Contain($"href=\"/administration/jobs{sibling}\""), path);

                var sectionUrl = section.Length == 0 ? "/administration/jobs" : $"/administration/jobs/{section}";
                var current = path == sectionUrl ? "page" : "location";
                Assert.That(tabs, Does.Contain($"aria-current=\"{current}\" href=\"{sectionUrl}\""), path);
                if (path != sectionUrl)
                    Assert.That(breadcrumb, Does.Contain($"href=\"{sectionUrl}\""), path);
                if (path.EndsWith("/edit"))
                    Assert.That(breadcrumb, Does.Contain($"href=\"/administration/jobs/schedules/{id}\">Diagnostic schedule"), path);
                if (path == "/administration/jobs")
                    Assert.That(body, Does.Contain("Recent job executions").And.Contain($"/administration/jobs/executions/{receipt.ExecutionId}"));
            }
            Assert.That(await browser.GetStringAsync("/administration/jobs/schedules"), Does.Contain("href=\"/administration/jobs/schedules/new\""));
            using var noRedirects = ui.CreateClient(new() { AllowAutoRedirect = false });
            using var oldRoute = await noRedirects.GetAsync("/administration/runtime/jobs/schedules?limit=10");
            Assert.That(oldRoute.StatusCode, Is.EqualTo(HttpStatusCode.MovedPermanently));
            Assert.That(oldRoute.Headers.Location?.OriginalString, Is.EqualTo("/administration/jobs/schedules?limit=10"));
            using var missingSchedule = await browser.GetAsync("/administration/jobs/schedules/" + Guid.NewGuid());
            Assert.That(missingSchedule.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            using var lesson=await browser.GetAsync("/documentation/modules/scheduling/scheduled-jobs");
            Assert.That(lesson.StatusCode,Is.EqualTo(HttpStatusCode.OK));
            using (var uiTokens=await browser.GetFromJsonAsync<JsonDocument>("/api/antiforgery"))
                browser.DefaultRequestHeaders.Add("X-CSRF-TOKEN",uiTokens!.RootElement.GetProperty("data").GetProperty("requestToken").GetString());
            using var apiSchedule=JsonDocument.Parse(await client.GetStringAsync($"/api/jobs/schedules/{id}"));
            var revision=apiSchedule.RootElement.GetProperty("data").GetProperty("revision").GetGuid();
            using var resumed=await browser.PostAsync($"/administration/jobs/schedules/{id}?handler=Resume",new FormUrlEncodedContent(new Dictionary<string,string>
            { ["expectedRevision"]=revision.ToString(), ["confirmed"]="true" }));
            Assert.That(resumed.StatusCode,Is.EqualTo(HttpStatusCode.OK));
            Assert.That(await browser.GetStringAsync($"/administration/jobs/schedules/{id}"),Does.Contain("Enabled"));
            var html=await browser.GetStringAsync($"/administration/jobs/schedules/{id}");
            Assert.That(html,Does.Contain($"/administration/jobs/schedules/{id}/edit"));
            Assert.That(await browser.GetStringAsync("/administration/jobs/schedules"),Does.Contain("Diagnostic schedule"));
            Assert.That((await browser.GetAsync("/api/jobs/schedules")).StatusCode,Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That((await browser.GetAsync("/administration/jobs/definitions/missing.job")).StatusCode,Is.EqualTo(HttpStatusCode.NotFound));
            var output=new StringWriter(); var error=new StringWriter();
            var result=await new CliApp(new StringReader(""),output,error).RunAsync([
                "--connection",connection,"--actor","cli-admin","--json","jobs","schedules","run",id.ToString(),"--request-id",Guid.NewGuid().ToString()]);
            Assert.That(result,Is.Zero,error.ToString());
            Assert.That(output.ToString(),Does.Contain("executionId"));
            var filteredExecutions = $"/administration/jobs/executions?scheduleId={id}&limit=1";
            var firstPage = await browser.GetStringAsync(filteredExecutions);
            Assert.That(firstPage, Does.Contain($"limit=1&amp;offset=1&amp;scheduleId={id}\">Next page").And.Contain("rel=\"next\""));
            var lastPage = await browser.GetStringAsync(filteredExecutions + "&offset=1");
            Assert.That(lastPage, Does.Contain("rel=\"prev\"").And.Not.Contain("rel=\"next\""));
            await using var db=new SchedulingDbContext(ModuleContexts.Options<SchedulingDbContext>("scheduling",connection));
            Assert.That(await db.Executions.CountAsync(),Is.EqualTo(2));
            Assert.That(await db.Executions.AllAsync(e=>e.Status==JobExecutionStatus.Pending),Is.True,"No scheduler role is running.");
            using var heartbeat=await client.GetAsync("/api/runtime/instances");
            Assert.That(heartbeat.StatusCode,Is.EqualTo(HttpStatusCode.OK));
            Assert.That(await heartbeat.Content.ReadAsStringAsync(),Does.Contain("available"));
        });
    }
    [Test]
    public async Task Runtime_instance_direct_load_shows_heartbeat_state_and_details()
    {
        await InDatabase(async connection =>
        {
            await using var db = new NpgsqlConnection(connection);
            await db.OpenAsync();
            await using var seed = new NpgsqlCommand("""
                INSERT INTO runtime.instances(instance_id, host_name, application_version, active_roles, started_at, last_heartbeat_at)
                VALUES ('fresh-instance', 'runtime-host', '1.2.3', ARRAY['ui','api'], now() - interval '1 day', now()),
                       ('stale-instance', 'runtime-host', '1.2.3', ARRAY['scheduler'], '2026-01-01 00:00:00Z', '2026-01-01 00:15:00Z')
                """, db);
            await seed.ExecuteNonQueryAsync();

            await using var ui = Factory(connection, "ui");
            using var browser = ui.CreateClient();
            var fresh = await browser.GetStringAsync("/administration/runtime/instances/fresh-instance");
            var stale = await browser.GetStringAsync("/administration/runtime/instances/stale-instance");
            Assert.Multiple(() =>
            {
                Assert.That(fresh, Does.Contain("is-available").And.Contain("Instance details").And.Contain("fresh-instance"));
                Assert.That(fresh, Does.Contain("runtime-instance.css").And.Contain("User interface").And.Contain("1.2.3"));
                Assert.That(stale, Does.Contain("is-unavailable").And.Contain("Last heartbeat").And.Contain("2026-01-01 00:15:00 UTC"));
                Assert.That(stale, Does.Contain("<time datetime=\"2026-01-01T00:15:00").And.Contain("not application readiness"));
                var breadcrumb = stale.Split("class=\"entity-breadcrumb\"", 2)[1].Split("</nav>", 2)[0];
                Assert.That(breadcrumb, Does.Contain("href=\"/administration/runtime\"")
                    .And.Contain("aria-current=\"page\">runtime-host"));
            });
            using var missing = await browser.GetAsync("/administration/runtime/instances/missing-instance");
            Assert.That(missing.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        });
    }

    [Test]
    public async Task Administrative_reads_and_writes_are_denied_before_database_access_without_grants()
    {
        await using var factory=Factory("Host=127.0.0.1;Port=1;Database=none;Username=none;Timeout=1","ui,api")
            .WithWebHostBuilder(builder=>builder.ConfigureServices(services=>
                Microsoft.Extensions.DependencyInjection.ServiceCollectionServiceExtensions.AddSingleton<DERP.Abstractions.IOperationAuthorizer>(services,new Deny())));
        using var client=factory.CreateClient();
        foreach(var path in new[] { "/api/jobs/definitions","/api/jobs/schedules","/api/jobs/executions","/api/runtime/instances",
            "/administration/runtime","/administration/jobs","/administration/jobs/schedules","/administration/jobs/definitions" })
            Assert.That((await client.GetAsync(path)).StatusCode,Is.EqualTo(HttpStatusCode.Forbidden),path);
        using(var tokens=await client.GetFromJsonAsync<JsonDocument>("/api/antiforgery"))
            client.DefaultRequestHeaders.Add("X-CSRF-TOKEN",tokens!.RootElement.GetProperty("data").GetProperty("requestToken").GetString());
        var id=Guid.NewGuid();
        var request=new SaveJobSchedule(id,"scheduling.diagnostic","Denied","0 0/15 * * * ?","UTC",false,null,JsonSerializer.SerializeToElement(new {}));
        Assert.That((await client.PostAsJsonAsync("/api/jobs/schedules",request)).StatusCode,Is.EqualTo(HttpStatusCode.Forbidden));
    }
    private sealed class Deny : DERP.Abstractions.IOperationAuthorizer
    {
        public Task<bool> IsAllowed(string operation,Guid resourceId,CancellationToken cancellationToken=default)=>Task.FromResult(false);
    }

    private static async Task<JobRunReceipt> Receipt(HttpResponseMessage response)
    {
        using var data=JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return data.RootElement.GetProperty("data").Deserialize<JobRunReceipt>(new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
    }
    private static DerpWebApiTests.DerpWebApplicationFactory Factory(string connection,string roles)=>new(new Dictionary<string,string?>
    { ["ConnectionStrings:Derp"]=connection,["Runtime:Roles"]=roles });
    private static async Task InDatabase(Func<string,Task> action)
    {
        var settings=new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("DERP_MIGRATIONS_TEST_POSTGRES_CONNECTION_STRING")??ModuleContexts.DesignTimeConnection) { Database="postgres" };
        await using var admin=new NpgsqlConnection(settings.ConnectionString); await admin.OpenAsync();
        var name="derp_runtime_admin_"+Guid.NewGuid().ToString("N");
        await using(var create=new NpgsqlCommand($"CREATE DATABASE \"{name}\"",admin)) await create.ExecuteNonQueryAsync();
        try
        {
            settings.Database=name;
            var contexts=ModuleContexts.CreateAll(settings.ConnectionString);
            try { foreach(var context in contexts) await context.Database.MigrateAsync(); }
            finally { foreach(var context in contexts) await context.DisposeAsync(); }
            await action(settings.ConnectionString);
        }
        finally { NpgsqlConnection.ClearAllPools(); await using var drop=new NpgsqlCommand($"DROP DATABASE \"{name}\" WITH (FORCE)",admin); await drop.ExecuteNonQueryAsync(); }
    }
}
