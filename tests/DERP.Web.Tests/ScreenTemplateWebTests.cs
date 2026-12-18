using System.Net;
using DERP.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DERP.Web.Tests;

public sealed partial class WebWriteTests
{
    [TestCase("/sales/orders", "Sales orders")]
    [TestCase("/sales/orders/approvals", "Sales order approvals")]
    [TestCase("/master-data/customers", "Customers")]
    [TestCase("/master-data/vendors", "Vendors")]
    [TestCase("/master-data/items", "Items")]
    [TestCase("/warehouse/warehouses", "Warehouses")]
    public async Task List_templates_have_shared_anatomy_honest_empty_and_invalid_states(string path, string title)
    {
        var html = await Get(path);
        var configurable = path == "/master-data/customers";
        Assert.That(html, configurable ? Does.Contain("data-view-kind=\"configurable\"").And.Contain("Configurable view · Role layout")
            : Does.Contain("data-view-kind=\"static\"").And.Contain("Static view · Razor"));
        Assert.That(html, Does.Contain("data-screen-template=\"list\"").And.Contain("data-section-key=\"filters\"")
            .And.Contain("data-section-key=\"results\"").And.Contain($"aria-label=\"{title} actions\"")
            .And.Contain("Records on this page: 0.").And.Contain($"No {title.ToLowerInvariant()} found."));
        Assert.That(html, configurable ? Does.Contain("Edit role layout") : Does.Not.Contain("Edit role layout"));
        html = await Get(path + "?PageNumber=2");
        Assert.That(html, Does.Contain("Previous").And.Contain("Page 2"));
        html = await Get(path + "?PageNumber=0");
        Assert.That(html, Does.Contain("Results were not loaded.").And.Not.Contain("No records found.")
            .And.Not.Contain("class=\"pagination\"").And.Not.Contain("Records on this page:"));
    }

    [Test]
    public async Task Customer_list_places_breadcrumbs_in_the_workspace_bar()
    {
        var html = await Get("/master-data/customers");
        Assert.That(html, Does.Match("""(?s)<div class="workspace-bar">\s*<nav[^>]*class="entity-breadcrumb".*?Shared masters.*?Customers.*?</nav>\s*<p class="session-context">.*?</p>\s*</div>"""));
        Assert.That(html, Does.Match("""(?s)<footer class="app-footer">(?:(?!</footer>).)*Configurable view · Role layout.*?<a href="/ui/screens/customers.list/layout"[^>]*aria-label="Edit role layout"[^>]*>.*?</footer>"""));
        Assert.That(System.Text.RegularExpressions.Regex.Matches(html, "aria-label=\"Edit role layout\"").Count, Is.EqualTo(1));
        Assert.That(System.Text.RegularExpressions.Regex.Matches(html, "aria-label=\"Breadcrumb\"").Count, Is.EqualTo(1));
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

    [TestCase("/sales/orders")]
    [TestCase("/sales/orders/approvals")]
    public async Task Sales_list_templates_preserve_filters_and_distinguish_invalid_results(string path)
    {
        var html = await Get(path + "?Search=TemplateSearch&Status=0&From=2026-01-01&To=2026-01-31&PageNumber=2");
        Assert.That(html, Does.Match("""(?s)<div class="workspace-bar">\s*<nav[^>]*class="entity-breadcrumb".*?</nav>\s*<p class="session-context">.*?</p>\s*</div>"""));
        Assert.That(System.Text.RegularExpressions.Regex.Matches(html, "aria-label=\"Breadcrumb\"").Count, Is.EqualTo(1));
        Assert.That(html, Does.Contain("Search=TemplateSearch").And.Contain("Status=Draft")
            .And.Contain("From=2026-01-01").And.Contain("To=2026-01-31").And.Contain("PageNumber=1"));
        foreach (var query in new[] { "Status=999", "From=2026-02-01&To=2026-01-01", "From=invalid", "Search=" + new string('x', 101) })
        {
            html = await Get(path + "?" + query);
            Assert.That(html, Does.Contain("Results were not loaded.").And.Not.Contain("Records on this page:")
                .And.Not.Contain("class=\"pagination\"").And.Not.Contain("No sales orders found.")
                .And.Not.Contain("No sales order approvals found."));
        }
    }

    [Test]
    public async Task Template_gallery_is_read_only_metadata_with_real_entry_points_and_distinct_layout_terms()
    {
        await using var host = factory.WithWebHostBuilder(b => b.ConfigureServices(s => {
            s.RemoveAll<IOperationAuthorizer>(); s.AddSingleton<IOperationAuthorizer, ScreenRegistryReadOnly>();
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
        Assert.That(await Get("/ui"), Does.Contain("/ui/templates").And.Contain("Screen templates"));
        Assert.That(await Get("/ui/screens"), Does.Contain("/ui/templates"));
    }
}
