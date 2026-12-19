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
        var configurable = path.StartsWith("/master-data/", StringComparison.Ordinal);
        Assert.That(html, configurable ? Does.Contain("data-view-kind=\"configurable\"").And.Contain("Configurable view · Role layout")
            : Does.Contain("data-view-kind=\"static\"").And.Contain("Static view · Razor"));
        Assert.That(html, path == "/warehouse/warehouses"
            ? Does.Contain("data-section-key=\"filters\"")
            : Does.Match("""<form[^>]*class="filter-bar"[^>]*role="search"[^>]*aria-label="Search and filters"[^>]*>""")
                .And.Not.Contain("data-section-key=\"filters\""));
        Assert.That(html, Does.Contain("data-screen-template=\"list\"")
            .And.Contain("<div data-section-key=\"results\">").And.Contain($"aria-label=\"{title} actions\"")
            .And.Contain($"<table aria-label=\"{title}\">").And.Not.Contain("<caption>"));
        var usesResultsPagination = path != "/warehouse/warehouses";
        Assert.That(html, configurable
            ? Does.Contain("<td class=\"table-empty\" colspan=\"3\">No results</td>").And.Not.Contain("results-pagination__pages")
            : usesResultsPagination ? Does.Contain($"No {title.ToLowerInvariant()} found.").And.Not.Contain("results-pagination__pages")
            : Does.Contain("Records on this page: 0.").And.Contain($"No {title.ToLowerInvariant()} found."));
        Assert.That(html, configurable ? Does.Contain("Edit role layout") : Does.Not.Contain("Edit role layout"));
        html = await Get(path + "?PageNumber=2");
        Assert.That(html, Does.Contain("Previous").And.Contain(usesResultsPagination ? "No results on page 2" : "Page 2"));
        html = await Get(path + "?PageNumber=0");
        Assert.That(html, Does.Contain("Results were not loaded.").And.Not.Contain("No records found.")
            .And.Not.Contain("class=\"pagination\"").And.Not.Contain("Records on this page:")
            .And.Not.Contain("table-empty").And.Not.Contain("results-pagination"));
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

    [TestCase("customers")]
    [TestCase("items")]
    [TestCase("vendors")]
    public async Task List_template_keeps_feature_owned_search_and_record_links(string collection)
    {
        var name = "TemplateSearch" + Guid.NewGuid().ToString("N");
        var path = "/master-data/" + collection;
        var created = await Master(collection, null, name);
        var record = collection == "customers" ? CustomerTabPath(created) : $"{path}/{WarehousePathId(created)}";
        var html = await Get(path + "?Search=" + name);
        Assert.That(html, Does.Contain(name).And.Contain("Showing 1 to 1 of 1 results").And.Contain($"href=\"{record}\""));
        html = await Get(path + "?Search=" + name + "&PageNumber=2");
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
                .And.Not.Contain("results-pagination").And.Not.Contain("No sales orders found.")
                .And.Not.Contain("No sales order approvals found."));
        }
    }

    [Test]
    public async Task Sales_order_document_shows_draft_facts_in_compact_rows()
    {
        await Master("customers", "SUMMARY-C", "Summary customer");
        var itemId = WarehousePathId(await Master("items", "SUMMARY-I", "Summary item"));
        var path = await Create("/sales/orders/new", new()
        {
            ["Input.PartnerNumber"] = "SUMMARY-C",
            ["Input.Date"] = "2026-01-15"
        });

        var html = await Get(path);
        Assert.That(html, Does.Match("""<div class="entity-summary" data-region-key="summary">\s*<dl class="status-bar" aria-label="Sales order summary">"""));
        Assert.That(html, Does.Match("""<dt>Order date</dt>\s*<dd>\s*2026-01-15\s*</dd>""")
            .And.Match("""<dt>Lines</dt>\s*<dd>\s*0\s*</dd>""")
            .And.Match("""<dt>Order total</dt>\s*<dd>\s*\$0\.00\s*</dd>"""));
        Assert.That(html, Does.Match("""<dl class="status-bar sales-order-facts" aria-label="Sales order details">\s*<div class="status-bar__item"><dt>Customer</dt><dd><a href="/master-data/customers/[^"]+">[^<]*Summary customer</a>""")
            .And.Contain("<dt>Customer PO reference</dt><dd>Not provided</dd>")
            .And.Contain("<dt>Lifecycle</dt><dd>Draft</dd>")
            .And.Not.Contain("Header information"));
        Assert.That(html, Does.Match("""(?s)<section data-region-key="main" id="sales-order-document">\s*<dl\b.*?<dt>Ship to</dt><dd>Not selected</dd>.*?<dt>Bill to</dt><dd>Not selected</dd>.*?</dl>\s*<div id="order-lines">\s*<div class="table-scroll"><table>\s*<caption>Agreed order lines</caption>.*?<td class="table-empty" colspan="4">\s*No order lines\s*<details[^>]*>\s*<summary>Add an order line</summary>\s*<form[^>]*handler=AddLine""")
            .And.Not.Contain("Transaction lines"));

        var fields = new Dictionary<string, string>
        {
            ["Line.CommandId"] = Hidden(html, "Line.CommandId"), ["Line.ItemId"] = itemId.ToString(),
            ["Line.Quantity"] = "", ["Line.Price"] = "12.50"
        };
        using (var invalid = await Post(path + "?handler=AddLine", fields))
        {
            Assert.That(invalid.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(await invalid.Content.ReadAsStringAsync(),
                Does.Contain("""<details class="sales-order-add-line" open="open">""")
                    .And.Contain("The Quantity field is required."));
        }
        fields["Line.Quantity"] = "2";
        for (var i = 0; i < 2; i++)
        {
            using var saved = await Post(path + "?handler=AddLine", fields);
            Assert.That(await AssertRedirect(saved), Is.EqualTo(path + "#order-lines"));
        }
        html = await Get(path);
        Assert.That(html, Does.Match("""<dt>Lines</dt>\s*<dd>\s*1\s*</dd>""")
            .And.Match("""<dt>Order total</dt>\s*<dd>\s*\$25\.00\s*</dd>""")
            .And.Contain("Summary item").And.Contain("<tfoot>").And.Contain("handler=AddLine")
            .And.Not.Contain("No order lines"));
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
