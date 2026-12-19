using System.Net;
using System.Text.RegularExpressions;
using DERP.Web.Pages.Learn;
using DERP.Web.UserInterfaceManagement;
using Microsoft.AspNetCore.Http;

namespace DERP.Web.Tests;

public sealed class GlossaryPageTests
{
    [Test]
    public void Canonical_terms_have_unique_stable_anchors_and_related_links_resolve()
    {
        var glossary = new GlossaryModel().Glossary;
        var ids = Regex.Matches(glossary.Html, "id=\"([^\"]+)\"").Select(m => m.Groups[1].Value).ToArray();
        Assert.That(ids.Distinct().Count(), Is.EqualTo(ids.Length));
        foreach (var term in glossary.Terms) Assert.That(ids, Does.Contain(term.Anchor));
        foreach (Match link in Regex.Matches(glossary.Html, "href=\"#([^\"]+)\""))
            Assert.That(ids, Does.Contain(link.Groups[1].Value));
        foreach (var anchor in new[]
        {
            "accounts-payable-ap", "accounts-receivable-ar", "cost-of-goods-sold-cogs", "profit-and-loss-pl",
            "screen", "widget", "posting", "capability", "capability-id", "operation", "business-process",
            "interface-surface", "exposure", "coverage", "parity", "attribution", "traceability", "capability-reference"
        })
            Assert.That(ids, Does.Contain(anchor));
        Assert.That(glossary.Html, Does.Contain("<table>").And.Contain("<strong>").And.Contain("https://github.com/drusellers/derp/blob/main/docs/"));
    }

    [TestCase("glossary", "/Learn/Glossary")]
    [TestCase("learning", "/Learn/Index")]
    public void Learning_destinations_select_their_actual_pages(string id, string page)
    {
        var destination = new NavigationRegistry().Find(id)!;
        Assert.That(destination.Category, Is.EqualTo("Learning"));
        var context = new DefaultHttpContext();
        context.Request.RouteValues["page"] = page;
        Assert.That(WorkspaceNavigationResolver.Match(destination, context).Current, Is.EqualTo("page"));
        Assert.That(new NavigationRegistry().Find("decision-graphs")!.Category, Is.EqualTo("Learning"));
    }

    [Test]
    public async Task Learning_is_read_only_and_available_without_database_or_guided_processes()
    {
        await using var factory = new DerpWebApiTests.DerpWebApplicationFactory(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Derp"] = "Host=127.0.0.1;Port=1;Database=unavailable;Username=none;Password=none;Timeout=1",
            ["Processes:Enabled"] = "false"
        });
        using var client = factory.CreateClient();
        foreach (var path in new[] { "/learn", "/learn/glossary" })
        {
            var html = await client.GetStringAsync(path);
            var main = Regex.Match(html, "<main\\b[\\s\\S]*?</main>").Value;
            Assert.That(main, Is.Not.Empty.And.Not.Contain("<form").And.Not.Contain("<button").And.Not.Contain("<script"));
            var relatedPage = path == "/learn" ? "/learn/glossary" : "/learn";
            Assert.That(main, Does.Contain($"href=\"{relatedPage}\"").And.Contain("href=\"/setup/decision-graphs\""));
        }
        var index = Regex.Match(await client.GetStringAsync("/learn"), "<main\\b[\\s\\S]*?</main>").Value;
        foreach (Match link in Regex.Matches(index, "href=\"([^\"#]+)\""))
        {
            using var response = await client.GetAsync(link.Groups[1].Value);
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), link.Groups[1].Value);
        }
    }
}
