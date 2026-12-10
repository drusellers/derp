using DERP.Web.UserInterfaceManagement;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace DERP.Web.Tests;

/// <summary>Responsibility inventory: JSON UI adapters are not public business APIs.</summary>
public sealed class RuntimeSurfaceCharacterizationTests
{
    [Test]
    public void Combined_host_retains_browser_and_programmatic_surfaces()
    {
        using var factory = new DerpWebApiTests.DerpWebApplicationFactory();
        using var client = factory.CreateClient();
        var routes = factory.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>().Select(e => e.RoutePattern.RawText?.Trim('/')).ToArray();
        Assert.Multiple(() =>
        {
            Assert.That(routes, Does.Contain("api/ui/layouts/{id:guid}"));
            Assert.That(routes, Does.Contain("api/ui/capabilities/resolve"));
            Assert.That(routes, Does.Contain("api/ims/planning/shortages"));
            Assert.That(routes, Does.Contain("api/antiforgery"));
            Assert.That(routes, Does.Contain("api/status"));
            Assert.That(routes, Does.Contain("livez"));
            Assert.That(factory.Services.GetService<WidgetRegistry>(), Is.Not.Null);
        });
    }
}
