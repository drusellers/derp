using System.Net;
using System.Text.RegularExpressions;

namespace DERP.Web.Tests;

public sealed class WorkspaceLayoutTests
{
    [TestCase("/", "/", "page", 0)]
    [TestCase("/open-work?role=accounting", "/open-work", "page", 0)]
    [TestCase("/pages", "/pages", "page", 0)]
    [TestCase("/setup/decision-graphs", "/learning", "location", 4)]
    [TestCase("/learning", "/learning", "page", 0)]
    [TestCase("/learn", "/learning", "location", 0)]
    [TestCase("/learn/glossary", "/learning", "location", 0)]
    [TestCase("/learn/draft-review-post", "/learning", "location", 0)]
    [TestCase("/edi", "/edi", "page", 4)]
    [TestCase("/documentation/edi/x12-document-support", "/documentation", "location", 0)]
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
            Assert.That(html, Does.Contain("id=\"theme-toggle\"").And.Not.Contain("writes audited as web-dev"));
            Assert.That(html, Does.Contain("""<p class="session-context">Signed in as <strong>test-user</strong></p>"""));
        });
        foreach (Match navigation in navigations)
        {
            var header = Regex.Match(navigation.Value, """(?s)<div class="sidebar-header">(.*?)<div class="sidebar-content" """).Groups[1].Value;
            Assert.That(header, Does.Match("""(?s)<p class="nav-heading sidebar-workspace-name"[^>]*>.*?</p>\s*<div class="sidebar-quick-links">\s*<a href="/".*?</a>\s*<a href="/open-work"""));
            Assert.That(header, Does.Contain("sidebar-workspace-name")
                .And.Contain("href=\"/\" class=\"sidebar-icon overview-link\" aria-label=\"Overview\" title=\"Overview\"")
                .And.Contain("M18 8c0 3.613")
                .And.Contain("href=\"/open-work\" class=\"sidebar-icon\" aria-label=\"Open Work\"")
                .And.Not.Contain("href=\"/pages\""));
            var bottom = Regex.Match(navigation.Value, """(?s)<div class="sidebar-bottom">.*?</nav>""").Value;
            Assert.That(bottom, Does.Not.Contain("href=\"/open-work\""));
            var footer = Regex.Match(bottom, """(?s)<div class="sidebar-footer">(.*)</div>""").Value;
            Assert.That(Regex.Matches(footer, "<a\\b"), Has.Count.EqualTo(4));
            Assert.That(footer, Does.Contain("href=\"/pages\" class=\"sidebar-icon all-pages-link\" aria-label=\"All pages\" title=\"All pages\"")
                .And.Contain("M7 8h8M7 12h10M7 16h6"));
            Assert.That(footer, Does.Contain("aria-label=\"Settings\"").And.Contain("href=\"/documentation\"").And.Contain("aria-label=\"Documentation\"")
                .And.Contain("<svg").And.Contain("aria-hidden=\"true\""));
            Assert.That(footer, Does.Contain("aria-label=\"Learning\"").And.Contain("href=\"/learning\"").And.Not.Contain("<details")
                .And.Contain("M14 17H5").And.Contain("M21.42 10.922"));
            Assert.That(footer.IndexOf("aria-label=\"Settings\"", StringComparison.Ordinal), Is.LessThan(footer.IndexOf("aria-label=\"Learning\"", StringComparison.Ordinal)));
            Assert.That(footer.IndexOf("aria-label=\"Learning\"", StringComparison.Ordinal), Is.LessThan(footer.IndexOf("aria-label=\"Documentation\"", StringComparison.Ordinal)));
            var activeLinks = Regex.Matches(navigation.Value, """<a\b[^>]*aria-current="[^"]+"[^>]*>""");
            Assert.That(activeLinks.Count, Is.EqualTo(1), navigation.Value);
            Assert.That(activeLinks[0].Value, Does.Contain($"href=\"{destination}\"").And.Contain($"aria-current=\"{current}\""));
        }
        var ids = Regex.Matches(html, "\\bid=\"([^\"]+)\"").Select(m => m.Groups[1].Value).ToArray();
        Assert.That(ids.Distinct().Count(), Is.EqualTo(ids.Length));
    }
    [TestCase("/documentation", "Documentation", false)]
    [TestCase("/documentation/api?q=GET", "API reference", true)]
    [TestCase("/documentation/cli", "CLI reference", true)]
    [TestCase("/documentation/database", "Database reference", true)]
    [TestCase("/documentation/modules?includeHosts=true", "Module reference", true)]
    public async Task Documentation_breadcrumbs_show_the_page_hierarchy_in_the_workspace_bar(
        string path, string title, bool hasParent)
    {
        await using var factory = new DerpWebApiTests.DerpWebApplicationFactory();
        using var client = factory.CreateClient();
        var html = await client.GetStringAsync(path);
        var breadcrumb = Regex.Match(html, """(?s)<div class="workspace-bar">\s*<nav[^>]*aria-label="Breadcrumb"[^>]*>(.*?)</nav>""");
        var ancestry = hasParent ? """<li><a href="/documentation">Documentation</a></li>""" : "";
        Assert.That(Regex.Replace(breadcrumb.Groups[1].Value.Trim(), @">\s+<", "><"),
            Is.EqualTo($"""<ol>{ancestry}<li aria-current="page">{title}</li></ol>"""));
        Assert.That(Regex.Matches(html, "aria-label=\"Breadcrumb\"").Count, Is.EqualTo(1));
        Assert.That(html, Does.Not.Contain("""<p><a href="/documentation">Documentation</a> /"""));
    }

    [Test]
    public async Task Learning_landing_links_to_existing_reference_pages_without_a_flyout()
    {
        await using var factory = new DerpWebApiTests.DerpWebApplicationFactory();
        using var client = factory.CreateClient();
        var html = await client.GetStringAsync("/learning");
        Assert.That(html, Does.Contain("<h1>Learning</h1>").And.Contain("Business guides")
            .And.Contain("href=\"/learn\"").And.Contain("href=\"/learn/glossary\"")
            .And.Contain("href=\"/setup/decision-graphs\"").And.Not.Contain("learning-menu"));
        var main = Regex.Match(html, """(?s)<main\\b.*?</main>""").Value;
        Assert.That(main, Does.Not.Contain("<form"));
        using var unknown = await client.GetAsync("/learning/unknown");
        Assert.That(unknown.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That(await client.GetStringAsync("/learn"), Does.Contain("Accounting and payments"));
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
