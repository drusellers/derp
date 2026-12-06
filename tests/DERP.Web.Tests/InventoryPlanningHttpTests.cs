using System.Net;
using System.Net.Http.Json;
using DERP.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace DERP.Web.Tests;

public sealed class InventoryPlanningHttpTests
{
    [TestCase("/api/ims/planning/inventory")]
    [TestCase("/api/ims/planning/inventory?planningDate=2026-10-20&limit=101")]
    [TestCase("/api/ims/planning/inventory?planningDate=2026-10-20&itemId=00000000-0000-0000-0000-000000000000")]
    public async Task Invalid_inventory_queries_are_rejected_before_database_access(string path)
    {
        await using var factory = new DerpWebApiTests.DerpWebApplicationFactory();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync(path);
        Assert.That(response.StatusCode,Is.EqualTo(HttpStatusCode.BadRequest));
    }
    [Test]
    public async Task Inventory_explicit_scope_denial_returns_403_without_database_access_or_counts()
    {
        await using var factory = new DerpWebApiTests.DerpWebApplicationFactory();
        await using var denied = factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            services.AddSingleton<IOperationAuthorizer>(new Deny())));
        using var client = denied.CreateClient();
        using var response = await client.GetAsync($"/api/ims/planning/inventory?itemId={Guid.NewGuid()}&planningDate=2026-10-20");
        Assert.That(response.StatusCode,Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That(await response.Content.ReadAsStringAsync(),Does.Not.Contain("\"count\""));
    }
    private sealed class Deny : IOperationAuthorizer
    {
        public Task<bool> IsAllowed(string operation,Guid resourceId,CancellationToken ct=default) => Task.FromResult(false);
    }

    [TestCase("/api/ims/planning/proposals/refresh/bulk")]
    [TestCase("/api/ims/planning/proposals/refresh/bulk/preview")]
    public async Task Bulk_operations_require_antiforgery(string path)
    {
        await using var factory = new DerpWebApiTests.DerpWebApplicationFactory();
        using var client = factory.CreateClient();
        using var response = await client.PostAsJsonAsync(path,Array.Empty<object>());
        Assert.That(response.StatusCode,Is.EqualTo(HttpStatusCode.BadRequest));
    }
}
