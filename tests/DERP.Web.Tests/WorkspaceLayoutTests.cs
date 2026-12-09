using System.Net;
using System.Text.RegularExpressions;

namespace DERP.Web.Tests;

public sealed class WorkspaceLayoutTests
{
    [TestCase("/", "/", "page", 0)]
    [TestCase("/open-work?role=accounting", "/open-work", "page", 0)]
    [TestCase("/setup/decision-graphs", "/setup/decision-graphs", "page", 4)]
    [TestCase("/learn", "/learn", "page", 0)]
    [TestCase("/learn/glossary", "/learn/glossary", "page", 0)]
    [TestCase("/edi", "/edi", "page", 4)]
    [TestCase("/edi/documents", "/edi/documents", "page", 4)]
    [TestCase("/finance", "/finance", "page", 3)]
    [TestCase("/finance/journals/new", "/finance/journals", "location", 3)]
    [TestCase("/settings", "/settings", "page", 0)]
    [TestCase("/documentation", "/documentation", "page", 0)]
    [TestCase("/documentation/processes", "/documentation", "location", 0)]
    [TestCase("/documentation/modules", "/documentation", "location", 0)]
    [TestCase("/documentation/modules/graph", "/documentation", "location", 0)]
    public async Task Navigation_identifies_only_the_current_destination_in_each_responsive_copy(
        string path, string destination, string current, int workspace)
    {
        await using var factory = new DerpWebApiTests.DerpWebApplicationFactory();
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("Cookie", $"derp.workspace-role={new[] { "sales", "purchasing", "warehouse", "accounting", "setup" }[workspace]}");
        using var response = await client.GetAsync(path);
        var html = await response.Content.ReadAsStringAsync();
        var navigations = Regex.Matches(html, """<nav class="workspace-nav".*?</nav>""", RegexOptions.Singleline);
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(navigations.Count, Is.EqualTo(2));
            Assert.That(html, Does.Contain("href=\"#main\"").And.Contain("id=\"main\" tabindex=\"-1\""));
            Assert.That(html, Does.Contain("/css/tokens.css?v=").And.Contain("/js/theme.js?v="));
            Assert.That(html.IndexOf("/js/theme.js?v=", StringComparison.Ordinal), Is.LessThan(html.IndexOf("/css/tokens.css?v=", StringComparison.Ordinal)));
            Assert.That(html, Does.Contain("id=\"theme-toggle\"").And.Contain("no login"));
        });
        foreach (Match navigation in navigations)
        {
            Assert.That(navigation.Value, Does.Contain("sidebar-content").And.Contain("sidebar-footer").And.Contain("/pages"));
            var footer = Regex.Match(navigation.Value, """(?s)<div class="sidebar-footer">(.*)</div>""").Value;
            Assert.That(Regex.Matches(footer, "<a\\b"), Has.Count.EqualTo(5));
            Assert.That(footer, Does.Contain(">Settings</a>").And.Contain("href=\"/documentation\"").And.Contain("aria-label=\"Documentation\"")
                .And.Contain("<svg").And.Contain("aria-hidden=\"true\""));
            Assert.That(footer.IndexOf(">Settings</a>", StringComparison.Ordinal), Is.LessThan(footer.IndexOf("class=\"documentation-link\"", StringComparison.Ordinal)));
            var activeLinks = Regex.Matches(navigation.Value, """<a\b[^>]*aria-current="[^"]+"[^>]*>""");
            Assert.That(activeLinks.Count, Is.EqualTo(1), navigation.Value);
            Assert.That(activeLinks[0].Value, Does.Contain($"href=\"{destination}\"").And.Contain($"aria-current=\"{current}\""));
        }
        var ids = Regex.Matches(html, "\\bid=\"([^\"]+)\"").Select(m => m.Groups[1].Value).ToArray();
        Assert.That(ids.Distinct().Count(), Is.EqualTo(ids.Length));
    }
    [Test]
    public async Task Home_groups_tasks_without_nested_link_cards()
    {
        await using var factory = new DerpWebApiTests.DerpWebApplicationFactory();
        using var client = factory.CreateClient();
        var html = await client.GetStringAsync("/");
        Assert.That(Regex.Matches(html, """<section class="task-section" aria-labelledby="[^"]+">""").Count, Is.EqualTo(6));
        Assert.That(html, Does.Contain("From document to ledger.").And.Not.Contain("class=\"card\""));
        Assert.That(html, Does.Contain("href=\"/order-to-cash/invoices\"").And.Contain("href=\"/procure-to-pay/payments\""));
    }
}
