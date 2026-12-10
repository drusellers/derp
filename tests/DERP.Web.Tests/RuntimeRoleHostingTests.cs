using System.Net;
using System.Text.Json;
using DERP.Abstractions.Runtime;
using DERP.Web.UserInterfaceManagement;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace DERP.Web.Tests;

public sealed class RuntimeRoleHostingTests
{
    [TestCase("ui", true, false)]
    [TestCase("api", false, true)]
    [TestCase("ui,api", true, true)]
    [TestCase("all", true, true)]
    public async Task Surfaces_follow_responsibility_not_JSON_format(string roles, bool ui, bool api)
    {
        await using var factory = Factory(roles);
        using var client = factory.CreateClient();
        var endpoints = factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Select(e => e.RoutePattern.RawText?.Trim('/')).ToArray();
        var context = factory.Services.GetRequiredService<IRuntimeContext>();
        Assert.Multiple(() =>
        {
            Assert.That(context.HasRole("ui"), Is.EqualTo(ui));
            Assert.That(context.HasRole("api"), Is.EqualTo(api));
            Assert.That(factory.Services.GetService<WidgetRegistry>() is not null, Is.EqualTo(ui));
            Assert.That(endpoints.Contains("api/ui/layouts/{id:guid}"), Is.EqualTo(ui));
            Assert.That(endpoints.Contains("api/ims/planning/shortages"), Is.EqualTo(api));
            Assert.That(endpoints.Contains("api/antiforgery"), Is.True);
        });
        using var status = await client.GetAsync("/api/status");
        Assert.That(status.StatusCode, Is.EqualTo(api ? HttpStatusCode.OK : HttpStatusCode.NotFound));
        if (ui)
        {
            using var home = await client.GetAsync("/");
            Assert.That(home.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        }
        else
        {
            using var home = await client.GetAsync("/");
            Assert.That(home.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(home.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        }
    }

    [TestCase("api")]
    [TestCase("ui,api")]
    public async Task OpenAPI_contains_programmatic_surfaces_not_browser_composition(string roles)
    {
        await using var factory = Factory(roles);
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/openapi/v1.json");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), await response.Content.ReadAsStringAsync());
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var paths = document.RootElement.GetProperty("paths").EnumerateObject().Select(p => p.Name).ToArray();
        Assert.That(paths, Does.Contain("/api/status"));
        Assert.That(paths.Any(p => p.StartsWith("/api/ui/", StringComparison.Ordinal)), Is.False);
    }

    [Test]
    public async Task Background_health_listener_has_no_ERP_or_UI_surfaces()
    {
        await using var factory = Factory("events", health: true);
        using var client = factory.CreateClient();
        Assert.That(factory.Services.GetService<WidgetRegistry>(), Is.Null);
        Assert.That((await client.GetAsync("/livez")).StatusCode, Is.EqualTo(HttpStatusCode.OK));
        foreach (var path in new[] { "/", "/api/status", "/api/ui/capabilities", "/api/antiforgery", "/openapi/v1.json", "/mcp" })
            Assert.That((await client.GetAsync(path)).StatusCode, Is.EqualTo(HttpStatusCode.NotFound), path);
    }

    private static DerpWebApiTests.DerpWebApplicationFactory Factory(string roles, bool health = false) => new(
        new Dictionary<string, string?> { ["Runtime:Roles"] = roles, ["Runtime:OperationalHttp:Enabled"] = health.ToString() });
}
