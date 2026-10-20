using System.Net;
using System.Net.Http.Json;
using DERP.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace DERP.Web.Tests;

public sealed class PlanningHttpTests
{
    [TestCase("/planning/proposals")]
    [TestCase("/planning/shortages")]
    [TestCase("/procure-to-pay/supplier-items")]
    public async Task Empty_planning_forms_render_without_database_inquiry(string path)
    {
        await using var factory = new DerpWebApiTests.DerpWebApplicationFactory();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync(path);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("text/html"));
    }

    [TestCase("/api/planning/shortages")]
    [TestCase("/api/planning/shortages?itemId=invalid&locationId=invalid&planningDate=invalid")]
    [TestCase("/api/planning/shortages?itemId=00000000-0000-0000-0000-000000000000&locationId=00000000-0000-0000-0000-000000000000&planningDate=2026-10-20")]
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
        using var response = await client.GetAsync($"/api/planning/shortages?itemId={Guid.NewGuid()}&locationId={Guid.NewGuid()}&planningDate=2026-10-20");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        Assert.That(await response.Content.ReadAsStringAsync(), Does.Not.Contain("\"data\""));
    }

    [Test]
    public async Task Supplier_writes_without_antiforgery_are_rejected_before_database_access()
    {
        await using var factory = new DerpWebApiTests.DerpWebApplicationFactory();
        using var client = factory.CreateClient();
        using var response = await client.PutAsJsonAsync($"/api/purchasing/supplier-items/{Guid.NewGuid()}/{Guid.NewGuid()}", new { leadTimeDays = 3 });
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    private sealed class Deny : IOperationAuthorizer
    {
        public Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken cancellationToken = default) => Task.FromResult(false);
    }
}
