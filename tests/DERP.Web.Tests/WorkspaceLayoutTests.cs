using System.Net;
using System.Text.RegularExpressions;

namespace DERP.Web.Tests;

public sealed class WorkspaceLayoutTests
{
    [TestCase("/", "/", "page")]
    [TestCase("/open-work?role=accounting", "/open-work", "page")]
    [TestCase("/setup/decision-graphs", "/setup/decision-graphs", "page")]
    [TestCase("/edi", "/edi", "page")]
    [TestCase("/edi/documents", "/edi/documents", "page")]
    [TestCase("/finance", "/finance", "page")]
    [TestCase("/finance/journals/new", "/finance/journals", "location")]
    public async Task Navigation_identifies_only_the_current_destination_in_each_responsive_copy(
        string path, string destination, string current)
    {
        await using var factory = new DerpWebApiTests.DerpWebApplicationFactory();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync(path);
        var html = await response.Content.ReadAsStringAsync();
        var navigations = Regex.Matches(html, """<nav class="workspace-nav".*?</nav>""", RegexOptions.Singleline);

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(navigations.Count, Is.EqualTo(2));
            Assert.That(html, Does.Contain("href=\"#main\""));
            Assert.That(html, Does.Contain("id=\"main\" tabindex=\"-1\""));
            Assert.That(html, Does.Contain("/css/tokens.css?v="));
            Assert.That(html, Does.Contain("/js/theme.js?v="));
            Assert.That(html.IndexOf("/js/theme.js?v=", StringComparison.Ordinal),
                Is.LessThan(html.IndexOf("/css/tokens.css?v=", StringComparison.Ordinal)));
            Assert.That(html, Does.Contain("id=\"theme-toggle\""));
            Assert.That(html, Does.Contain("aria-pressed=\"false\" hidden>Dark mode</button>"));
            Assert.That(html, Does.Contain("no login"));
        });
        foreach (Match navigation in navigations)
        {
            Assert.That(Regex.Matches(navigation.Value, """<hr class="nav-divider"\s*/?>""").Count, Is.EqualTo(1));
            Assert.That(navigation.Value, Does.Match("""(?s)>X12 document support</a>.*?<hr class="nav-divider"\s*/?>\s*<div class="nav-group">\s*<p class="nav-heading">Setup</p>"""));
            var masters = Regex.Match(navigation.Value, """(?s)<p class="nav-heading">Shared masters</p>(.*?)</div>""").Value;
            var setup = Regex.Match(navigation.Value, """(?s)<p class="nav-heading">Setup</p>(.*?)</div>""").Value;
            var edi = Regex.Match(navigation.Value, """(?s)<p class="nav-heading">EDI</p>(.*?)</div>""").Value;
            var configuration = Regex.Match(navigation.Value, """(?s)<p class="nav-heading">Configuration</p>(.*?)</div>""").Value;
            var learning = Regex.Match(navigation.Value, """(?s)<p class="nav-heading">Learning</p>(.*?)</div>""").Value;
            Assert.Multiple(() =>
            {
                Assert.That(edi, Does.Contain("href=\"/edi\"").And.Contain(">EDI setup</a>"));
                Assert.That(edi, Does.Contain("href=\"/edi/partners\"").And.Contain(">Trading partners</a>"));
                Assert.That(edi, Does.Contain("href=\"/edi/documents\"").And.Contain(">X12 document support</a>"));
                Assert.That(masters, Does.Not.Contain("/edi/"));
                Assert.That(setup, Does.Not.Contain("/edi/"));
                Assert.That(setup, Does.Contain("href=\"/onboarding\"").And.Contain("href=\"/functional-design\""));
                Assert.That(Regex.Matches(setup, "<a\\b").Count, Is.EqualTo(2));
                foreach (var destination in new[] { "/settings/payment-terms", "/settings/sales-posting", "/settings/purchase-posting",
                    "/settings/purchase-invoices", "/settings/tax", "/settings/ship-via", "/settings/freight", "/settings/email", "/configuration", "/llm" })
                    Assert.That(configuration, Does.Contain($"href=\"{destination}\""));
                Assert.That(learning, Does.Contain("href=\"/setup/decision-graphs\"").And.Contain("href=\"/setup/roles\""));
                Assert.That(learning, Does.Not.Contain("href=\"/configuration\""));
                Assert.That(configuration, Does.Contain(">LLM Settings</a>"));
                Assert.That(Regex.Matches(configuration, "href=\"/llm").Count, Is.EqualTo(1));
                Assert.That(configuration, Does.Not.Contain("<details").And.Not.Contain("LLM management"));
            });
            var activeLinks = Regex.Matches(navigation.Value, """<a\b[^>]*aria-current="[^"]+"[^>]*>""");
            Assert.That(activeLinks.Count, Is.EqualTo(1));
            Assert.Multiple(() =>
            {
                Assert.That(activeLinks[0].Value, Does.Contain($"href=\"{destination}\""));
                Assert.That(activeLinks[0].Value, Does.Contain($"aria-current=\"{current}\""));
            });
        }
    }

    [Test]
    public async Task Home_groups_tasks_without_nested_link_cards()
    {
        await using var factory = new DerpWebApiTests.DerpWebApplicationFactory();
        using var client = factory.CreateClient();
        var html = await client.GetStringAsync("/");
        Assert.Multiple(() =>
        {
            Assert.That(Regex.Matches(html, """<section class="task-section" aria-labelledby="[^"]+">""").Count, Is.EqualTo(6));
            Assert.That(html, Does.Contain("From document to ledger."));
            Assert.That(html, Does.Not.Contain("class=\"card\""));
            Assert.That(html, Does.Contain("href=\"/order-to-cash/invoices\""));
            Assert.That(html, Does.Contain("href=\"/procure-to-pay/payments\""));
        });
    }
}
