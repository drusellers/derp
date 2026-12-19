using System.Net;
using System.Text.RegularExpressions;
using DERP.Web.UserInterfaceManagement;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.DependencyInjection;

namespace DERP.Web.Tests;

public sealed partial class WebWriteTests
{
    [Test]
    public async Task All_screen_registry_discovers_every_routed_page_groups_aliases_and_keeps_composition_separate()
    {
        var registry = factory.Services.GetRequiredService<ScreenRegistry>().All();
        var pages = factory.Services.GetRequiredService<IActionDescriptorCollectionProvider>().ActionDescriptors.Items
            .OfType<PageActionDescriptor>().Where(p => p.AttributeRouteInfo?.Template is not null).ToArray();
        Assert.That(registry.Where(s => s.Technology == "Razor Page").Select(s => s.Id),
            Is.EquivalentTo(pages.Select(p => "page:" + p.RelativePath).Distinct()));
        Assert.That(registry.Select(s => s.Id).Distinct().Count(), Is.EqualTo(registry.Count));
        Assert.That(registry.Select(s => s.Key).Distinct().Count(), Is.EqualTo(registry.Count));
        Assert.That(registry.Count, Is.GreaterThan(50));
        Assert.That(registry.Where(s => s.Configurable).Select(s => s.CompositionKey), Is.EquivalentTo(
            factory.Services.GetRequiredService<RecordScreenRegistry>().All.Select(s => s.Key)
                .Concat(factory.Services.GetServices<CollectionScreenDefinition>().Select(s => s.Key))));
        var customers = registry.Single(s => s.CompositionKey == "sales.customers.detail");
        Assert.That(customers.Template, Is.EqualTo("Master"));
        Assert.That(customers.Routes, Has.Count.EqualTo(2));
        Assert.That(customers.CollectionPage, Is.EqualTo("/MasterData/Customers/Index"));
        var customerList = registry.Single(s => s.Id == "page:/Pages/MasterData/Customers/Index.cshtml");
        Assert.That(customerList.Configurable, Is.True, "The adopted customer collection has its own layout metadata.");
        var list = registry.Single(s => s.Id == "page:/Pages/MasterData/Vendors/Index.cshtml");
        Assert.That(list.Key, Is.EqualTo("purchasing.vendors.list"));
        Assert.That(list.Template, Is.EqualTo("List")); Assert.That(list.Configurable, Is.True);
        var edit = registry.Single(s => s.Id == "page:/Pages/MasterData/Customers/Edit.cshtml");
        Assert.That(edit.Routes.Any(r => r.EndsWith("/new")), Is.True);
        Assert.That(edit.Configurable, Is.False);
        Assert.That(registry.Single(s => s.Id == "page:/Pages/Sales/Orders/Details.cshtml").Template, Is.EqualTo("Transaction"));
        Assert.That(registry.SelectMany(s => s.Routes).Any(r => r.StartsWith("/api/") || r == "/livez"), Is.False);
        Assert.That(registry.Any(s => s.Id.Contains("/Shared/")), Is.False);

        var html = await Get("/ui/screens?Search=page%3A%2FPages%2FMasterData%2FVendors%2FIndex.cshtml");
        Assert.That(html, Does.Contain("All routed screens").And.Contain("1 matching screens")
            .And.Contain("aria-label=\"Configurable &#xB7; Role layout\"").And.Contain("Open vendors"));
        Assert.That(html, Does.Contain("data-registry-id=\"" + list.Id + "\"").And.Contain("<td>List</td>"));
        html = await Get("/ui/screens?Search=mvc%3ACustomers.Detail");
        Assert.That(html, Does.Contain("aria-label=\"Configurable &#xB7; Role layout\"").And.Contain("Inspect layouts").And.Contain("Choose a record"));
        Assert.That(html, Does.Contain("href=\"/ui/screens/sales.customers.detail\""));
        html = await Get("/ui/screens/" + list.Key);
        Assert.That(html, Does.Contain("Saved layouts").And.Contain("Edit collection role layout"));
        html = await Get("/ui/screens/sales.customers.detail");
        Assert.That(html, Does.Contain("Saved layouts").And.Contain("Role assignments").And.Contain("sales.customers.detail"));
        using (var missing = await client.GetAsync("/ui/screens/not-a-screen"))
            Assert.That(missing.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        using (var legacy = await client.GetAsync("/ui/screens?screen=sales.customers.detail"))
        {
            Assert.That(legacy.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
            Assert.That(legacy.Headers.Location!.OriginalString, Does.StartWith("/ui/screens/sales.customers.detail"));
        }
        html = await Get("/ui/screens?Search=unmatchable-registry-search");
        Assert.That(html, Does.Contain("No screens found."));
        html = await Get("/ui/screens?RegistryPage=2");
        Assert.That(html, Does.Contain("Previous screens").And.Contain("registry page 2"));
        foreach (var query in new[] { "RegistryPage=0", "Search=" + new string('x', 201) })
        {
            using var invalid = await client.GetAsync("/ui/screens?" + query);
            Assert.That(invalid.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        }
    }

    [Test]
    public async Task Screen_registry_combines_search_and_filters_before_paging()
    {
        static string[] Rows(string html) => Regex.Matches(html, "data-registry-id=\"([^\"]+)\"")
            .Select(match => WebUtility.HtmlDecode(match.Groups[1].Value)).ToArray();

        var registry = factory.Services.GetRequiredService<ScreenRegistry>().All();
        var expected = registry.Where(s => !s.Configurable && s.Technology == "Razor Page" && s.Id.StartsWith("page:"))
            .Select(s => s.Id).ToArray();
        const string query = "Search=page%3A&ViewKind=Static&Technology=Razor%20Page";
        var html = await Get("/ui/screens?" + query);
        Assert.That(html, Does.Contain($"{expected.Length} matching screens").And.Contain("aria-label=\"Static &#xB7; Code-defined\""));
        Assert.That(Rows(html), Is.EqualTo(expected.Take(50)));

        var next = WebUtility.HtmlDecode(Regex.Match(html, "href=\"([^\"]+)\">Next screens</a>").Groups[1].Value);
        Assert.That(next, Does.Contain("Search=page%3A").And.Contain("ViewKind=Static").And.Contain("Technology=Razor%20Page"));
        Assert.That(Rows(await Get(next)), Is.EqualTo(expected.Skip(50).Take(50)));

        var mvcTechnology = registry.Single(s => s.Id == "mvc:Customers.Detail").Technology;
        html = await Get("/ui/screens?Search=mvc%3ACustomers.Detail&ViewKind=Configurable&Technology=" + Uri.EscapeDataString(mvcTechnology));
        Assert.That(Rows(html), Is.EqualTo(new[] { "mvc:Customers.Detail" }));
        Assert.That(html, Does.Contain("aria-label=\"Configurable &#xB7; Role layout\""));
        html = await Get("/ui/screens?Search=mvc%3ACustomers.Detail&ViewKind=Static&Technology=" + Uri.EscapeDataString(mvcTechnology));
        Assert.That(Rows(html), Is.Empty);
        html = await Get("/ui/screens?Search=mvc%3ACustomers.Detail&ViewKind=Configurable&Technology=Razor%20Page");
        Assert.That(Rows(html), Is.Empty);
    }
}
