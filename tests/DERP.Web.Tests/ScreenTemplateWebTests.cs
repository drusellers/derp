using System.Net;
using DERP.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DERP.Web.Tests;

public sealed partial class WebWriteTests
{
    [TestCase("/master-data/customers", "Customers")]
    [TestCase("/master-data/vendors", "Vendors")]
    [TestCase("/master-data/items", "Items")]
    [TestCase("/warehouse/warehouses", "Warehouses")]
    public async Task List_templates_have_shared_anatomy_honest_empty_and_invalid_states(string path, string title)
    {
        var html = await Get(path);
        Assert.That(html, Does.Contain("data-view-kind=\"static\"").And.Contain("Static view · Razor"));
        Assert.That(html, Does.Contain("data-screen-template=\"list\"").And.Contain("data-section-key=\"filters\"")
            .And.Contain("data-section-key=\"results\"").And.Contain($"aria-label=\"{title} actions\"")
            .And.Contain("Records on this page: 0.").And.Contain($"No {title.ToLowerInvariant()} found.")
            .And.Not.Contain("Edit role layout"));
        html = await Get(path + "?PageNumber=2");
        Assert.That(html, Does.Contain("Previous").And.Contain("Page 2"));
        html = await Get(path + "?PageNumber=0");
        Assert.That(html, Does.Contain("Results were not loaded.").And.Not.Contain("No records found.")
            .And.Not.Contain("class=\"pagination\"").And.Not.Contain("Records on this page:"));
    }

    [Test]
    public async Task List_template_keeps_feature_owned_search_and_record_links()
    {
        var name = "TemplateSearch" + Guid.NewGuid().ToString("N");
        var record = CustomerTabPath(await Master("customers", null, name));
        var html = await Get("/master-data/customers?Search=" + name);
        Assert.That(html, Does.Contain(name).And.Contain("Records on this page: 1.").And.Contain($"href=\"{record}\""));
        html = await Get("/master-data/customers?Search=" + name + "&PageNumber=2");
        Assert.That(html, Does.Contain("Search=" + name).And.Contain("PageNumber=1").And.Contain("Previous"));
    }

    [Test]
    public async Task Template_gallery_is_read_only_metadata_with_real_entry_points_and_distinct_layout_terms()
    {
        await using var host = factory.WithWebHostBuilder(b => b.ConfigureServices(s => {
            s.RemoveAll<IOperationAuthorizer>(); s.AddSingleton<IOperationAuthorizer, ScreenCatalogReadOnly>();
        }));
        using var reader = host.CreateClient();
        using var response = await reader.GetAsync("/ui/templates");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(response.Headers.CacheControl?.NoStore, Is.True);
        var html = await response.Content.ReadAsStringAsync();
        foreach (var family in new[] { "List", "Master", "Editor", "Transaction" })
            Assert.That(html, Does.Contain($"aria-label=\"{family} anatomy preview\""));
        Assert.That(html, Does.Contain("Saved layout").And.Contain("/master-data/customers").And.Contain("/sales/orders")
            .And.Not.Contain("data-widget-key").And.Not.Contain("data-layout-canvas"));
        using var post = await reader.PostAsync("/ui/templates", new FormUrlEncodedContent(new Dictionary<string, string>()));
        Assert.That(post.StatusCode, Is.AnyOf(HttpStatusCode.BadRequest, HttpStatusCode.MethodNotAllowed));
        Assert.That(await Get("/settings"), Does.Contain("/ui/templates").And.Contain("Screen templates"));
        Assert.That(await Get("/ui/screens"), Does.Contain("/ui/templates"));
    }
}
