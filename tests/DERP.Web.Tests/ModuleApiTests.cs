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
    public async Task Web_matrix_uses_registered_http_browser_and_mcp_adapters_without_executing_them()
    {
        await using var factory = new DerpWebApiTests.DerpWebApplicationFactory(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Derp"] = "Host=127.0.0.1;Port=1;Database=unused;Username=unused;Password=unused;Timeout=1"
        });
        using var client = factory.CreateClient();
        using var detail = JsonDocument.Parse(await client.GetStringAsync("/api/modules/wms.warehouse-execution/surface"));
        var data = detail.RootElement.GetProperty("data");
        var coverage = data.GetProperty("interfaceCoverage");
        var operationId = DERP.ModuleDeclarations.WarehouseManagementPublicSurface.ConfirmPickOperationId;
        var rows = coverage.GetProperty("rows").EnumerateArray()
            .Where(row => row.GetProperty("operationId").GetString() == operationId)
            .ToDictionary(row => row.GetProperty("interface").GetString()!, row => row.GetProperty("state").GetString());
        Assert.That(rows["http"], Is.EqualTo("supported"));
        Assert.That(rows["ui"], Is.EqualTo("supported"));
        Assert.That(rows["cli"], Is.EqualTo("unassessed"));
        Assert.That(rows["mcp"], Is.EqualTo("excluded"));
        Assert.That(coverage.GetProperty("totals").GetProperty("assessedRequired").GetInt32(), Is.EqualTo(2));
        var bindings = data.GetProperty("surfaces").EnumerateArray().Where(s =>
            s.TryGetProperty("operationId", out var operation) && operation.GetString() == operationId).ToArray();
        Assert.That(bindings.Select(s => s.GetProperty("invocation").GetString()), Is.EquivalentTo(new[]
        {
            "POST /api/wms/warehouse/outbound/{id:guid}/confirm-pick", "POST /warehouse/outbound/{id:guid} (Input.Action=Confirm)"
        }));
        Assert.That(bindings.All(s => s.GetProperty("bindingVerified").GetBoolean()
            && s.GetProperty("businessCapabilityId").GetProperty("value").GetString() == "wms.warehouse-execution.confirm-pick"), Is.True);

        using var sales = JsonDocument.Parse(await client.GetStringAsync("/api/modules/sales-operations/surface"));
        var submit = sales.RootElement.GetProperty("data").GetProperty("surfaces").EnumerateArray().Where(s =>
            s.TryGetProperty("operationId", out var operation) && operation.GetString() == DERP.ModuleDeclarations.SalesOperationsPublicSurface.SubmitOrderWithVersionId).ToArray();
        Assert.That(submit.Select(s => s.GetProperty("channel").GetString()), Is.EquivalentTo(new[] { "http", "ui" }));
        using var salesRecords = JsonDocument.Parse(await client.GetStringAsync("/api/modules/oms.sales/surface"));
        var resourceRow = salesRecords.RootElement.GetProperty("data").GetProperty("surfaces").EnumerateArray()
            .Single(s => s.GetProperty("id").GetString() == "http:POST /api/oms/sales/orders/{orderId:guid}/submit");
        Assert.That(resourceRow.GetProperty("bindingVerified").GetBoolean(), Is.False);
        Assert.That(resourceRow.TryGetProperty("operationId", out _), Is.False);

        using var module = JsonDocument.Parse(await client.GetStringAsync("/api/modules/module-management/surface"));
        var tools = module.RootElement.GetProperty("data").GetProperty("surfaces").EnumerateArray()
            .Where(s => s.GetProperty("channel").GetString() == "mcp");
        Assert.That(tools.Select(s => (s.GetProperty("invocation").GetString(), s.GetProperty("operationId").GetString(),
            s.GetProperty("bindingVerified").GetBoolean())), Is.EquivalentTo(new[]
        {
            ("list_modules", "modules.list", true), ("get_module", "modules.surface", true),
            ("get_module_operation_schemas", "modules.schemas", true), ("list_business_capabilities", "modules.capabilities", true)
        }));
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
        using var warehouse = JsonDocument.Parse(await client.GetStringAsync("/api/modules/warehouse-execution/surface"));
        var warehouseData = warehouse.RootElement.GetProperty("data");
        var uiRow = warehouseData.GetProperty("interfaceCoverage").GetProperty("rows").EnumerateArray()
            .Single(row => row.GetProperty("operationId").GetString() == DERP.ModuleDeclarations.WarehouseManagementPublicSurface.ConfirmPickOperationId
                && row.GetProperty("interface").GetString() == "ui");
        Assert.That(uiRow.GetProperty("state").GetString(), Is.EqualTo("unassessed"));
        Assert.That(uiRow.GetProperty("verifiedSurfaceIds").GetArrayLength(), Is.Zero);
        var report = await client.GetStringAsync("/documentation/modules/warehouse-execution/interfaces");
        Assert.That(report, Does.Contain("ui:denied").And.Not.Contain("Input.Action=Confirm"));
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
            "/documentation/modules/warehouse-execution/interfaces", "/documentation/capabilities",
            "/documentation/modules/warehouse-execution/capabilities", "/api/modules/capabilities",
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
