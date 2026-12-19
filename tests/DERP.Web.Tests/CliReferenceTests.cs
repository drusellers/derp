using System.Net;
using DERP.ApplicationComposition;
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
        var model = new CliModel(DerpModules.CreateRegistry());
        IEnumerable<CliModel.Command> Commands() => model.Sections.SelectMany(section => section.Modules).SelectMany(group => group.Items);
        model.OnGet(null);
        Assert.That(Commands().Count(), Is.GreaterThan(100));
        Assert.That(Commands().Select(command => command.Path).Distinct().Count(), Is.EqualTo(Commands().Count()));
        Assert.That(model.Sections.First().IsSubsystem, Is.True);
        Assert.That(model.Sections.Single(section => section.Key == "mdm").Modules.Select(group => group.Name), Does.Contain("DERP.Customers"));
        var integrations = model.Sections.Single(section => section.Key == "integrations");
        Assert.That(integrations.Modules.Single(group => group.Name == "DERP.EdiIntegration").Items.Select(command => command.Path),
            Does.Contain("edi receive"), "The more specific CLI root wins over the generic edi root.");
        model.OnGet(" CUSTOMER LIST ");
        Assert.That(Commands().Select(command => command.Path), Is.EqualTo(new[] { "customer list" }));
        model.OnGet("--contact-name");
        Assert.That(Commands().Any(command => command.Path == "customer create"), Is.True);

        await using var factory = new DerpWebApiTests.DerpWebApplicationFactory();
        using var client = factory.CreateClient();
        var html = await client.GetStringAsync("/documentation/cli?q=CUSTOMER%20LIST");
        Assert.That(html, Does.Contain("customer list").And.Not.Contain("vendor list"));
        html = await client.GetStringAsync("/documentation/cli?q=DERP.Customers");
        Assert.That(html, Does.Contain("id=\"cli-section-mdm\"").And.Contain("<h3>DERP.Customers</h3>")
            .And.Contain("customer list").And.Not.Contain("vendor list"));
        html = await client.GetStringAsync("/documentation/cli?q=" + Uri.EscapeDataString("<script>alert(1)</script>"));
        Assert.That(html, Does.Contain("No commands match your search.")
            .And.Contain("&lt;script&gt;").And.Not.Contain("<script>alert(1)</script>"));
    }
}
