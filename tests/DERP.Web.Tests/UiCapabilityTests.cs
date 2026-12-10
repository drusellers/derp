using DERP.Web.Pages.Settings;
using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using System.Text.Json;
using DERP.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DERP.Web.Tests;

public sealed class UiCapabilityTests
{
    private static DerpWebApiTests.DerpWebApplicationFactory Factory() => new(new Dictionary<string, string?>
    {
        ["Runtime:Roles"] = "ui,api",
        ["ConnectionStrings:Derp"] = "Host=127.0.0.1;Port=1;Database=unavailable;Username=none;Password=do-not-export;Timeout=1;Command Timeout=1"
    });
    [Test]
    public async Task Static_registry_and_settings_address_work_without_a_database()
    {
        await using var factory = Factory(); using var client = factory.CreateClient();
        using var scope = factory.Services.CreateScope();
        var queries = scope.ServiceProvider.GetRequiredService<UiCapabilityQueries>();
        var list = await queries.ListAsync(new(Kind: "screen", Limit: 100), default);
        Assert.That(list.Total, Is.GreaterThan(50));
        var settings = await queries.GetAsync("screen", SettingsScreens.SalesPosting, default);
        Assert.That(settings.Adoption, Is.EqualTo(UiAdoption.Addressable));
        var field = await queries.GetAsync("field", "screen:settings.sales-posting:revenue-account", default);
        Assert.That(field.Details.GetProperty("valueKind").GetString(), Is.EqualTo("account-number"));
        var transient = await queries.GetAsync("composition", "transient", default);
        Assert.That(transient.Details.GetProperty("contract").GetProperty("executionSupported").GetBoolean(), Is.False);
        var widget = await queries.GetAsync("widget", "receivables.customer-terms", default);
        Assert.That(widget.Availability, Is.EqualTo(UiAvailability.NeedsContext));
        Assert.That(widget.Details.GetProperty("usage").GetProperty("standaloneSupported").GetBoolean(), Is.False);
        var json = JsonSerializer.Serialize(new[] { settings, field, transient, widget }, UiJson.Options);
        Assert.That(json, Does.Not.Contain("do-not-export").And.Not.Contain("/Views/").And.Not.Contain("CustomerScreenContext"));
        var address = await scope.ServiceProvider.GetRequiredService<ScreenAddressResolver>().ResolveAsync(new(SettingsScreens.SalesPosting), default);
        Assert.That(address.Url, Is.EqualTo("/settings/sales-posting"));
        Assert.That(address.Capabilities, Is.EquivalentTo(new[] { "host-settings" }));
    }
    [Test]
    public async Task Inspector_can_see_requirements_without_having_business_permissions()
    {
        await using var factory = Factory().WithWebHostBuilder(b => b.ConfigureServices(s =>
        {
            s.RemoveAll<IOperationAuthorizer>(); s.AddSingleton<IOperationAuthorizer>(new Inspector());
        }));
        using var client = factory.CreateClient(); using var scope = factory.Services.CreateScope();
        var queries = scope.ServiceProvider.GetRequiredService<UiCapabilityQueries>();
        var action = await queries.GetAsync("action", "screen:settings.sales-posting:settings.sales-posting.save", default);
        Assert.That(action.Availability, Is.EqualTo(UiAvailability.Denied));
        Assert.That(action.Permissions, Does.Contain("WriteConfiguration"));
        var createField = await queries.GetAsync("field", "screen:settings.sales-posting:revenue-account-new-number", default);
        Assert.That(createField.Availability, Is.EqualTo(UiAvailability.NeedsContext));
        Assert.ThrowsAsync<UnauthorizedAccessException>(() => scope.ServiceProvider.GetRequiredService<ScreenAddressResolver>().ResolveAsync(new(SettingsScreens.SalesPosting), default));
    }
    [Test]
    public async Task Filters_and_schema_are_deterministic_and_bounds_are_enforced()
    {
        await using var factory = Factory(); using var client = factory.CreateClient(); using var scope = factory.Services.CreateScope();
        var queries = scope.ServiceProvider.GetRequiredService<UiCapabilityQueries>();
        var first = await queries.ListAsync(new(Kind: "widget", Context: "customer"), default);
        var second = await queries.ListAsync(new(Kind: "widget", Context: "customer"), default);
        Assert.That(first.Items.Select(i => i.Key), Does.Contain("sales.customer-details"));
        var fields = await queries.ListAsync(new(Kind: "field", Context: "customer"), default);
        Assert.That(fields.Items.Select(i => i.Key), Does.Contain("widget:sales.customer-details:number"));
        Assert.That(JsonSerializer.Serialize(first, UiJson.Options), Is.EqualTo(JsonSerializer.Serialize(second, UiJson.Options)));
        Assert.ThrowsAsync<ArgumentException>(() => queries.ListAsync(new(Limit: 101), default));
        Assert.ThrowsAsync<ArgumentException>(() => queries.ListAsync(new(Kind: "unknown"), default));
        Assert.ThrowsAsync<KeyNotFoundException>(() => queries.GetAsync("widget", "not-a-widget", default));
    }
    [Test]
    public async Task Http_and_MCP_expose_the_same_read_only_contracts_and_resolution()
    {
        await using var factory = Factory(); using var client = factory.CreateClient();
        using var response = await client.GetAsync("/api/ui/capabilities?kind=screen&limit=100");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(response.Headers.CacheControl?.NoStore, Is.True);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var data = document.RootElement.GetProperty("data");
        Assert.That(data.GetProperty("schemaVersion").GetString(), Is.EqualTo("1"));
        using var noToken = await client.PostAsJsonAsync("/api/ui/capabilities/resolve", new { screen = SettingsScreens.SalesPosting });
        Assert.That(noToken.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        using var token = JsonDocument.Parse(await client.GetStringAsync("/api/antiforgery"));
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/ui/capabilities/resolve") { Content = JsonContent.Create(new { screen = SettingsScreens.SalesPosting }) };
        request.Headers.Add("X-CSRF-TOKEN", token.RootElement.GetProperty("data").GetProperty("requestToken").GetString());
        using var resolved = await client.SendAsync(request);
        Assert.That(resolved.StatusCode, Is.EqualTo(HttpStatusCode.OK), await resolved.Content.ReadAsStringAsync());
        Assert.That((await client.GetAsync("/api/ui/capabilities?limit=101")).StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        await using var transport = new HttpClientTransport(new HttpClientTransportOptions { Endpoint = new Uri(client.BaseAddress!, "/mcp"), EnableStandaloneGetStream = false }, client);
        await using var mcp = await McpClient.CreateAsync(transport);
        var tools = await mcp.ListToolsAsync();
        Assert.That(tools.Select(t => t.Name), Does.Contain("list_ui_capabilities").And.Contain("get_ui_capability").And.Contain("resolve_ui_address"));
        var result = await mcp.CallToolAsync("list_ui_capabilities", new Dictionary<string, object?> { ["kind"] = "screen", ["limit"] = 100 });
        Assert.That(result.IsError, Is.Not.True, string.Join("\n", result.Content.OfType<TextContentBlock>().Select(t => t.Text)));
        Assert.That(result.StructuredContent!.Value.GetProperty("total").GetInt32(), Is.EqualTo(data.GetProperty("total").GetInt32()));
        var address = await mcp.CallToolAsync("resolve_ui_address", new Dictionary<string, object?> { ["address"] = new { screen = SettingsScreens.SalesPosting } });
        Assert.That(address.IsError, Is.Not.True);
        Assert.That(address.StructuredContent!.Value.GetProperty("url").GetString(), Is.EqualTo("/settings/sales-posting"));
    }

    [Test]
    public async Task Explorer_and_management_links_describe_definitions_without_loading_records()
    {
        await using var factory = Factory(); using var client = factory.CreateClient();
        var html = await client.GetStringAsync("/ui/capabilities?Kind=field&Key=screen%3Asettings.sales-posting%3Arevenue-account");
        Assert.That(html, Does.Contain("UI capability explorer").And.Contain("account-number").And.Contain("Contract and schemas"));
        Assert.That(await client.GetStringAsync("/ui/screens/settings.sales-posting"), Does.Contain("Addressable").And.Contain("revenue-account"));
        Assert.That(await client.GetStringAsync("/ui/screens/pages.settings.salesposting"), Does.Contain(SettingsScreens.SalesPosting));
        Assert.That(await client.GetStringAsync("/ui/screens?screen=pages.settings.salesposting"), Does.Contain(SettingsScreens.SalesPosting));
        Assert.That(await client.GetStringAsync("/ui/widgets/receivables.customer-terms"), Does.Contain("NeedsContext").And.Contain("open-terms"));
        Assert.That(await client.GetStringAsync("/ui"), Does.Contain("UI capability explorer"));
        Assert.That((await client.GetAsync("/ui/capabilities?Kind=unknown")).StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [Test]
    public async Task Metadata_inspection_requires_its_own_permission()
    {
        await using var factory = Factory().WithWebHostBuilder(b => b.ConfigureServices(s =>
        { s.RemoveAll<IOperationAuthorizer>(); s.AddSingleton<IOperationAuthorizer>(new Denied()); }));
        using var client = factory.CreateClient();
        Assert.That((await client.GetAsync("/ui/capabilities")).StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That((await client.GetAsync("/api/ui/capabilities")).StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }
    [Test]
    public async Task Canonical_link_generation_respects_PathBase()
    {
        await using var factory = Factory(); using var client = factory.CreateClient(); using var scope = factory.Services.CreateScope();
        var accessor = scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>();
        var previous = accessor.HttpContext;
        try
        {
            accessor.HttpContext = new DefaultHttpContext(); accessor.HttpContext.Request.PathBase = "/erp";
            var address = await scope.ServiceProvider.GetRequiredService<ScreenAddressResolver>().ResolveAsync(new(SettingsScreens.SalesPosting), default);
            Assert.That(address.Url, Is.EqualTo("/erp/settings/sales-posting"));
        }
        finally { accessor.HttpContext = previous; }
    }

    [Test]
    public async Task MCP_is_not_mapped_outside_Development()
    {
        await using var factory = Factory().WithWebHostBuilder(b => b.UseEnvironment("Production"));
        using var client = factory.CreateClient();
        using var response = await client.PostAsJsonAsync("/mcp", new { jsonrpc = "2.0", id = 1, method = "tools/list" });
        // The existing MCP boundary rejects non-Development requests before routing.
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        var endpoints = factory.Services.GetRequiredService<Microsoft.AspNetCore.Routing.EndpointDataSource>().Endpoints
            .OfType<Microsoft.AspNetCore.Routing.RouteEndpoint>();
        Assert.That(endpoints.Any(e => e.RoutePattern.RawText?.StartsWith("/mcp", StringComparison.Ordinal) == true), Is.False);
    }

    private sealed class Denied : IOperationAuthorizer
    {
        public Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken cancellationToken = default) => Task.FromResult(false);
    }

    private sealed class Inspector : IOperationAuthorizer
    {
        public Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken cancellationToken = default)
        {
            if (operation == "CreateAccount" && resourceId == Guid.Empty) throw new InvalidOperationException("Do not use an empty ID as account authorization.");
            return Task.FromResult(operation == "ReadScreenLayouts");
        }
    }
}
