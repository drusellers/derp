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

            await using var ui=Factory(connection,"ui"); using var browser=ui.CreateClient();
            foreach (var path in new[] { "/administration/runtime","/administration/runtime/jobs/schedules","/administration/runtime/jobs/executions",
                $"/administration/runtime/jobs/schedules/{id}",$"/administration/runtime/jobs/executions/{receipt.ExecutionId}",
                "/administration/runtime/jobs/definitions","/administration/runtime/jobs/definitions/scheduling.diagnostic",
                "/administration/runtime/jobs/schedules/new","/documentation/modules/scheduling/scheduled-jobs" })
            {
                using var page=await browser.GetAsync(path);
                Assert.That(page.StatusCode,Is.EqualTo(HttpStatusCode.OK),path+" "+await page.Content.ReadAsStringAsync());
            }
            using (var uiTokens=await browser.GetFromJsonAsync<JsonDocument>("/api/antiforgery"))
                browser.DefaultRequestHeaders.Add("X-CSRF-TOKEN",uiTokens!.RootElement.GetProperty("data").GetProperty("requestToken").GetString());
            using var apiSchedule=JsonDocument.Parse(await client.GetStringAsync($"/api/jobs/schedules/{id}"));
            var revision=apiSchedule.RootElement.GetProperty("data").GetProperty("revision").GetGuid();
            using var resumed=await browser.PostAsync($"/administration/runtime/jobs/schedules/{id}?handler=Resume",new FormUrlEncodedContent(new Dictionary<string,string>
            { ["expectedRevision"]=revision.ToString(), ["confirmed"]="true" }));
            Assert.That(resumed.StatusCode,Is.EqualTo(HttpStatusCode.OK));
            Assert.That(await browser.GetStringAsync($"/administration/runtime/jobs/schedules/{id}"),Does.Contain("Enabled"));
            var html=await browser.GetStringAsync($"/administration/runtime/jobs/schedules/{id}");
            Assert.That(html,Does.Contain($"/administration/runtime/jobs/schedules/{id}/edit"));
            Assert.That(await browser.GetStringAsync("/administration/runtime/jobs/schedules"),Does.Contain("Diagnostic schedule"));
            Assert.That((await browser.GetAsync("/api/jobs/schedules")).StatusCode,Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That((await browser.GetAsync("/administration/runtime/jobs/definitions/missing.job")).StatusCode,Is.EqualTo(HttpStatusCode.NotFound));
            var output=new StringWriter(); var error=new StringWriter();
            var result=await new CliApp(new StringReader(""),output,error).RunAsync([
                "--connection",connection,"--actor","cli-admin","--json","jobs","schedules","run",id.ToString(),"--request-id",Guid.NewGuid().ToString()]);
            Assert.That(result,Is.Zero,error.ToString());
            Assert.That(output.ToString(),Does.Contain("executionId"));
            await using var db=new SchedulingDbContext(ModuleContexts.Options<SchedulingDbContext>("scheduling",connection));
            Assert.That(await db.Executions.CountAsync(),Is.EqualTo(2));
            Assert.That(await db.Executions.AllAsync(e=>e.Status==JobExecutionStatus.Pending),Is.True,"No scheduler role is running.");
            using var heartbeat=await client.GetAsync("/api/runtime/instances");
            Assert.That(heartbeat.StatusCode,Is.EqualTo(HttpStatusCode.OK));
            Assert.That(await heartbeat.Content.ReadAsStringAsync(),Does.Contain("available"));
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
            "/administration/runtime","/administration/runtime/jobs/schedules","/administration/runtime/jobs/definitions" })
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
