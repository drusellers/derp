using System.Net;
using System.Net.Http.Json;
using DERP.Abstractions;
using DERP.Migrations;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace DERP.Web.Tests;

public sealed class PlanningHttpTests
{
    [TestCase("/planning/proposals")]
    [TestCase("/procure-to-pay/supplier-items")]
    public async Task Empty_planning_forms_load_master_pickers_without_executing_a_plan(string path)
    {
        var settings = new Npgsql.NpgsqlConnectionStringBuilder(
            Environment.GetEnvironmentVariable("DERP_WEB_TEST_POSTGRES_CONNECTION_STRING") ?? ModuleContexts.DesignTimeConnection)
            { Database = "derp_empty_planning_" + Guid.NewGuid().ToString("N") };
        var contexts = ModuleContexts.CreateAll(settings.ConnectionString);
        try
        {
            foreach (var db in contexts) await db.Database.MigrateAsync();
            await using var factory = new DerpWebApiTests.DerpWebApplicationFactory(new Dictionary<string, string?>
                { ["ConnectionStrings:Derp"] = settings.ConnectionString });
            using var client = factory.CreateClient();
            using var response = await client.GetAsync(path);
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("text/html"));
            Assert.That(await contexts.OfType<DERP.Planning.PlanningDbContext>().Single().Operations.CountAsync(), Is.Zero);
        }
        finally
        {
            await contexts[0].Database.EnsureDeletedAsync(); // Only the unique database created above.
            foreach (var db in contexts) await db.DisposeAsync();
        }
    }

    [TestCase("/api/ims/planning/shortages")]
    [TestCase("/api/ims/planning/shortages?itemId=invalid&warehouseId=invalid&planningDate=invalid")]
    [TestCase("/api/ims/planning/shortages?itemId=00000000-0000-0000-0000-000000000000&warehouseId=00000000-0000-0000-0000-000000000000&planningDate=2026-10-20")]
    public async Task Invalid_queries_are_problem_details_without_database_access(string path)
    {
        await using var factory = new DerpWebApiTests.DerpWebApplicationFactory();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync(path);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
    }

    [Test]
    public async Task Planning_permission_denial_returns_403_not_a_partial_plan()
    {
        await using var factory = new DerpWebApiTests.DerpWebApplicationFactory();
        await using var denied = factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            services.AddSingleton<IOperationAuthorizer>(new Deny())));
        using var client = denied.CreateClient();
        using var response = await client.GetAsync($"/api/ims/planning/shortages?itemId={Guid.NewGuid()}&warehouseId={Guid.NewGuid()}&planningDate=2026-10-20");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        Assert.That(await response.Content.ReadAsStringAsync(), Does.Not.Contain("\"data\""));
    }

    [Test]
    public async Task Supplier_writes_without_antiforgery_are_rejected_before_database_access()
    {
        await using var factory = new DerpWebApiTests.DerpWebApplicationFactory();
        using var client = factory.CreateClient();
        using var response = await client.PutAsJsonAsync($"/api/pms/purchasing/supplier-items/{Guid.NewGuid()}/{Guid.NewGuid()}", new { leadTimeDays = 3 });
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    private sealed class Deny : IOperationAuthorizer
    {
        public Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken cancellationToken = default) => Task.FromResult(false);
    }
}
