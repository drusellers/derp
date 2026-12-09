using System.Net;
using System.Text.Json;
using DERP.Abstractions;
using DERP.Abstractions.Modules;
using DERP.ModuleManagement;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;

namespace DERP.Web.Tests;

public sealed class ModuleApiTests
{
    [Test]
    public async Task Http_and_programmatic_discovery_share_owner_definitions_and_actual_ui_metadata()
    {
        await using var factory = new DerpWebApiTests.DerpWebApplicationFactory();
        using var client = factory.CreateClient();
        using var page = JsonDocument.Parse(await client.GetStringAsync("/api/modules?subsystem=wms&limit=1"));
        Assert.That(page.RootElement.GetProperty("data").GetProperty("total").GetInt32(), Is.EqualTo(3));
        using var detail = JsonDocument.Parse(await client.GetStringAsync("/api/modules/ims.inventory/surface"));
        var data = detail.RootElement.GetProperty("data");
        Assert.That(data.GetProperty("module").GetProperty("assemblyName").GetString(), Is.EqualTo("DERP.Inventory"));
        Assert.That(data.GetProperty("surfaces").EnumerateArray().Any(row => row.GetProperty("id").GetString() == "inventory.item-details"), Is.True);
        Assert.That(data.GetProperty("surfaces").EnumerateArray().All(row => !row.GetProperty("executable").GetBoolean()), Is.True);
        using var scope = factory.Services.CreateScope();
        var programmatic = await scope.ServiceProvider.GetRequiredService<ModuleQueries>().GetModuleSurface("ims.inventory");
        Assert.That(data.GetProperty("surfaces").GetArrayLength(), Is.EqualTo(programmatic.Surfaces.Count));
        using var missing = await client.GetAsync("/api/modules/unknown");
        Assert.That(missing.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        using var badPage = await client.GetAsync("/api/modules?limit=101");
        Assert.That(badPage.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [Test]
    public async Task Every_ui_permission_reference_has_an_explicit_module_authorization_mapping()
    {
        await using var factory = new DerpWebApiTests.DerpWebApplicationFactory();
        using var client = factory.CreateClient();
        using var scope = factory.Services.CreateScope();
        var registry = scope.ServiceProvider.GetRequiredService<ModuleRegistry>();
        var declared = registry.All.SelectMany(m => m.Permissions).Select(p => p.AuthorizationOperation ?? p.Id).ToHashSet(StringComparer.Ordinal);
        var queries = scope.ServiceProvider.GetRequiredService<DERP.UserInterfaceManagement.UiCapabilityQueries>();
        var missing = new HashSet<string>(StringComparer.Ordinal);
        for (var offset = 0; ; offset += 100)
        {
            var page = await queries.ListAsync(new(Limit: 100, Offset: offset), default);
            foreach (var row in page.Items)
            foreach (var permission in row.Permissions)
                if (!declared.Contains(permission)) missing.Add(row.Module + ":" + permission);
            if (offset + page.Items.Count >= page.Total) break;
        }
        Assert.That(missing, Is.Empty);
    }

    [Test]
    public async Task General_module_permission_never_grants_ui_definition_inspection()
    {
        await using var factory = new DerpWebApiTests.DerpWebApplicationFactory();
        using var restricted = factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            services.AddSingleton<IOperationAuthorizer>(new ModuleOnlyAuthorizer())));
        using var client = restricted.CreateClient();
        using var detail = JsonDocument.Parse(await client.GetStringAsync("/api/modules/inventory/surface"));
        var data = detail.RootElement.GetProperty("data");
        Assert.That(data.GetProperty("surfaces").GetArrayLength(), Is.Zero);
        Assert.That(data.GetProperty("unavailableChannels")[0].GetString(), Is.EqualTo("ui:denied"));
    }

    [Test]
    public async Task Module_endpoints_deny_before_listing_count_or_details()
    {
        await using var factory = new DerpWebApiTests.DerpWebApplicationFactory();
        using var restricted = factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            services.AddSingleton<IOperationAuthorizer>(new DenyAuthorizer())));
        using var client = restricted.CreateClient();
        foreach (var url in new[] { "/api/modules", "/api/modules/stock", "/api/modules/stock/surface",
            "/documentation/modules", "/documentation/modules/event-management", "/documentation/subsystems/wms",
            "/documentation/modules/unknown", "/documentation/subsystems/unknown",
            "/documentation/modules/payables/settings", "/documentation/modules/llm/settings" })
        {
            using var response = await client.GetAsync(url);
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        }
    }

    private sealed class ModuleOnlyAuthorizer : IOperationAuthorizer
    {
        public Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken cancellationToken = default) =>
            Task.FromResult(operation == ModuleQueries.ReadPermission);
    }
    private sealed class DenyAuthorizer : IOperationAuthorizer
    {
        public Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken cancellationToken = default) => Task.FromResult(false);
    }
}
