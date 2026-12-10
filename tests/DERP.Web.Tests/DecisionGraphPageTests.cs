using System.Net;
using System.Text.RegularExpressions;
using System.Text.Json;
using DERP.Abstractions;
using DERP.Web.Pages.Setup;

namespace DERP.Web.Tests;

public sealed class DecisionGraphPageTests
{
    [Test]
    public async Task Setup_navigation_links_to_a_rendered_graph_without_database_access()
    {
        await using var factory = new DerpWebApiTests.DerpWebApplicationFactory();
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("Cookie", "derp.workspace-role=setup");
        var html = await client.GetStringAsync("/setup/decision-graphs");
        // The learning hub replaces duplicated shell links. The destination still has a real route.
        var allPages = await client.GetStringAsync("/pages");
        Assert.That(allPages, Does.Contain("href=\"/setup/decision-graphs\""));
        Assert.That(html, Does.Contain("href=\"/setup/decision-graphs/sales/SubmitOrder\""));
        Assert.That(html, Does.Contain("SubmitOrder").And.Contain("Mermaid source").And.Contain("Text alternative"));
        Assert.That(html, Does.Not.Contain("https://cdn"));
    }

    [Test]
    public async Task Every_published_graph_and_archived_version_renders_the_real_nodes_and_branches()
    {
        await using var factory = new DerpWebApiTests.DerpWebApplicationFactory();
        using var client = factory.CreateClient();

        foreach (var entry in DecisionGraphsModel.Catalog)
        {
            for (var version = 1; version <= entry.Graph.Version; version++)
            {
                var model = new DecisionGraphsModel { PageContext = new() { HttpContext = new Microsoft.AspNetCore.Http.DefaultHttpContext(), RouteData = new() } };
                model.OnGet(entry.Process, entry.Graph.Id, version);
                var path = $"/setup/decision-graphs/{entry.Process}/{entry.Graph.Id}?version={version}";
                var html = await client.GetStringAsync(path);
                var payload = Regex.Match(html, """<script type="application/json" id="decision-graph-definition">(.*?)</script>""", RegexOptions.Singleline).Groups[1].Value;
                var definition = JsonSerializer.Deserialize<DecisionGraph>(payload, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
                Assert.That(definition.Id, Is.EqualTo(model.Graph.Id), path);
                Assert.That(definition.Version, Is.EqualTo(version), path);
                Assert.That(definition.Start, Is.EqualTo(model.Graph.Start), path);
                Assert.That(definition.Nodes, Is.EqualTo(model.Graph.Nodes), path);
                Assert.That(definition.Outcomes, Is.EqualTo(model.Graph.Outcomes), path);
                Assert.That(html, Does.Contain("/dist/decision-graphs.js?v=").And.Contain("/dist/decision-graphs.css?v="), path);
                Assert.That(html, Does.Contain($"Definition version {version}"), path);
            }
        }
    }

    [Test]
    public async Task Graph_identity_uses_paths_and_legacy_queries_redirect_without_conflicting_selectors()
    {
        await using var factory = new DerpWebApiTests.DerpWebApplicationFactory();
        using var client = factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        using var legacy = await client.GetAsync("/setup/decision-graphs?process=sales&operation=SubmitOrder&version=1");
        Assert.That(legacy.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(legacy.Headers.Location?.ToString(), Is.EqualTo("/setup/decision-graphs/sales/SubmitOrder?version=1"));
        var html = await client.GetStringAsync("/setup/decision-graphs/sales/SubmitOrder?version=1");
        Assert.That(html, Does.Contain("href=\"/setup/decision-graphs/sales/SubmitOrder?version=1\"")
            .And.Not.Contain("?process=").And.Not.Contain("&amp;operation="));
        foreach (var path in new[]
        {
            "/setup/decision-graphs/sales/SubmitOrder?process=purchasing",
            "/setup/decision-graphs/sales/SubmitOrder?operation=ShipOrder",
            "/setup/decision-graphs?process=sales&process=purchasing",
            "/setup/decision-graphs/sales/SubmitOrder?version=1&version=2"
        })
            Assert.That((await client.GetAsync(path)).StatusCode, Is.EqualTo(HttpStatusCode.BadRequest), path);
        foreach (var path in new[] { "/setup/decision-graphs/unknown/SubmitOrder", "/setup/decision-graphs/sales/Unknown", "/setup/decision-graphs/sales/SubmitOrder?version=99" })
            Assert.That((await client.GetAsync(path)).StatusCode, Is.EqualTo(HttpStatusCode.NotFound), path);
    }

    [TestCase("process=unknown&operation=SubmitOrder")]
    [TestCase("process=sales&operation=Unknown")]
    [TestCase("process=sales&operation=SubmitOrder&version=99")]
    [TestCase("process=stock&operation=StockPosting&version=0")]
    public async Task Unknown_definitions_do_not_silently_render_a_different_graph(string query)
    {
        await using var factory = new DerpWebApiTests.DerpWebApplicationFactory();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/setup/decision-graphs?" + query);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }
}
