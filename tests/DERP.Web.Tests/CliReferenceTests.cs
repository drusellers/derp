using System.Net;
using DERP.Web.Pages.Setup;

namespace DERP.Web.Tests;

public sealed class CliReferenceTests
{
    [Test]
    public async Task Hub_links_to_read_only_registered_command_reference()
    {
        await using var factory = new DerpWebApiTests.DerpWebApplicationFactory();
        using var client = factory.CreateClient();
        var hub = await client.GetStringAsync("/documentation");
        Assert.That(hub, Does.Contain("href=\"/documentation/cli\"").And.Contain("CLI reference"));
        using var response = await client.GetAsync("/documentation/cli");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var html = await response.Content.ReadAsStringAsync();
        Assert.That(html, Does.Contain("<h1>CLI reference</h1>").And.Contain("customer list")
            .And.Contain("--connection").And.Contain("DERP_ACTOR").And.Contain("aria-current=\"location\""));
        var main = html[html.IndexOf("<main", StringComparison.Ordinal)..html.IndexOf("</main>", StringComparison.Ordinal)];
        Assert.That(main, Does.Not.Contain("method=\"post\""));
    }

    [Test]
    public async Task Search_works_without_javascript_and_encodes_input()
    {
        var model = new CliModel();
        model.OnGet(null);
        Assert.That(model.Commands.Count, Is.GreaterThan(100));
        Assert.That(model.Commands.Select(command => command.Path).Distinct().Count(), Is.EqualTo(model.Commands.Count));
        model.OnGet(" CUSTOMER LIST ");
        Assert.That(model.Commands.Select(command => command.Path), Is.EqualTo(new[] { "customer list" }));
        model.OnGet("--contact-name");
        Assert.That(model.Commands.Any(command => command.Path == "customer create"), Is.True);

        await using var factory = new DerpWebApiTests.DerpWebApplicationFactory();
        using var client = factory.CreateClient();
        var html = await client.GetStringAsync("/documentation/cli?q=CUSTOMER%20LIST");
        Assert.That(html, Does.Contain("customer list").And.Not.Contain("vendor list"));
        html = await client.GetStringAsync("/documentation/cli?q=" + Uri.EscapeDataString("<script>alert(1)</script>"));
        Assert.That(html, Does.Contain("No commands match your search.")
            .And.Contain("&lt;script&gt;").And.Not.Contain("<script>alert(1)</script>"));
    }
}
