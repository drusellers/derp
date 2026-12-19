using System.Net;
using System.Text.RegularExpressions;
using DERP.Abstractions;
using DERP.Web.UserInterfaceManagement;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DERP.Web.Tests;

public sealed class WidgetRegistryPageTests
{
    private sealed class RegistryReader : IOperationAuthorizer
    {
        public Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken cancellationToken = default) =>
            Task.FromResult(operation is "ReadScreenLayouts" or "modules.catalog.read");
    }
    private sealed class DeniedReader : IOperationAuthorizer
    {
        public Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken cancellationToken = default) => Task.FromResult(false);
    }
    private interface IMetadataOnlyContext;
    private sealed class MustNotLoad : IWidgetLoader<IMetadataOnlyContext, object>
    {
        public Task<object> LoadAsync(IMetadataOnlyContext context, CancellationToken ct) => throw new InvalidOperationException("Registry must not load widget models.");
    }

    [TestCase("/ui/screens?Search=&ViewKind=&Technology=", "/ui/screens")]
    [TestCase("/ui/widgets", "/ui/widgets")]
    [TestCase("/ui/templates", "/ui/templates")]
    [TestCase("/ui/capabilities", "/ui/capabilities")]
    public async Task Ui_management_subnav_links_to_sibling_pages_and_marks_the_current_page(string request, string current)
    {
        await using var factory = new DerpWebApiTests.DerpWebApplicationFactory();
        await using var host = factory.WithWebHostBuilder(b => b.ConfigureServices(s =>
        {
            s.RemoveAll<IOperationAuthorizer>(); s.AddSingleton<IOperationAuthorizer, RegistryReader>();
        }));
        using var client = host.CreateClient();
        var html = await client.GetStringAsync(request);
        var nav = Regex.Match(html, """(?s)<nav class="entity-tabs" aria-label="User interface management">(.*?)</nav>""");
        Assert.That(nav.Success, Is.True);
        var links = Regex.Matches(nav.Groups[1].Value, """<a\b[^>]*href="([^"]+)"[^>]*>""").Cast<Match>().ToArray();
        Assert.That(links.Select(link => link.Groups[1].Value), Is.EqualTo(new[] { "/ui/screens", "/ui/widgets", "/ui/templates", "/ui/capabilities" }));
        Assert.That(links.Where(link => link.Value.Contains("aria-current=\"page\"")).Select(link => link.Groups[1].Value), Is.EqualTo(new[] { current }));
    }

    [Test]
    public async Task Registry_and_details_are_read_only_metadata_and_link_modules_and_screen_placements()
    {
        await using var factory = new DerpWebApiTests.DerpWebApplicationFactory(new Dictionary<string, string?> { ["Processes:Enabled"] = "false" });
        await using var host = factory.WithWebHostBuilder(b => b.ConfigureServices(s => {
            s.RemoveAll<IOperationAuthorizer>(); s.AddSingleton<IOperationAuthorizer, RegistryReader>();
        }));
        using var client = host.CreateClient();
        using var response = await client.GetAsync("/ui/widgets");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(response.Headers.CacheControl?.NoStore, Is.True);
        var html = await response.Content.ReadAsStringAsync();
        foreach (var widget in host.Services.GetRequiredService<WidgetRegistry>().All)
        {
            Assert.That(html, Does.Contain($"href=\"/ui/widgets/{widget.Key}\""));
            using var detail = await client.GetAsync("/ui/widgets/" + widget.Key);
            Assert.That(detail.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(detail.Headers.CacheControl?.NoStore, Is.True);
            var body = await detail.Content.ReadAsStringAsync();
            var owner = DERP.Web.Pages.Setup.ModuleCatalog.Current.Single(m => m.Name == widget.Module);
            Assert.That(body, Does.Contain($"/documentation/modules/{owner.Key}?includeHosts=true"));
            Assert.That((await client.GetAsync($"/documentation/modules/{owner.Key}?includeHosts=true")).StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(body, Does.Contain(widget.ConfigurationType.Name).And.Contain(widget.Permission)
                .And.Contain(widget.Module).And.Contain("Code-defined placements").And.Not.Contain("data-widget-key"));
        }
        html = await client.GetStringAsync("/ui/widgets/sales.customer-open-orders");
        Assert.That(html, Does.Contain("Fixed tab: Orders").And.Contain("/ui/screens/sales.customers.detail"));
        html = await client.GetStringAsync("/ui/widgets/sales.customer-details");
        Assert.That(html, Does.Contain("Code default").And.Contain("/documentation/modules/customers?includeHosts=true").And.Contain("CustomerDetailsConfiguration"));
        html = await client.GetStringAsync("/ui/widgets/processes.otc.orientation");
        Assert.That(html, Does.Contain("Disabled").And.Contain("Context-dependent").And.Contain("order-to-cash"));
        html = await client.GetStringAsync("/documentation/modules");
        Assert.That(html, Does.Contain("href=\"/ui/widgets/sales.customer-details\""));
        html = await client.GetStringAsync("/settings");
        Assert.That(html, Does.Contain("href=\"/ui\"").And.Not.Contain("href=\"/ui/widgets\""), "Settings links to the UI hub; child tools are not duplicated.");
        html = await client.GetStringAsync("/ui");
        Assert.That(html, Does.Contain("Open screens").And.Contain("Open widgets").And.Contain("Open screen templates")
            .And.Not.Contain("data-section-key=\"workspace-navigation\"").And.Not.Contain("Open workspace navigation"));
        using var missing = await client.GetAsync("/ui/widgets/not-registered");
        Assert.That(missing.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        foreach (var query in new[] { "PageNumber=0", "PageNumber=invalid", "Search=" + new string('x', 201) })
        {
            using var invalid = await client.GetAsync("/ui/widgets?" + query);
            Assert.That(invalid.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        }
        html = await client.GetStringAsync("/ui/widgets?Search=no-matching-widget");
        Assert.That(html, Does.Contain("No widgets found."));
        using var post = await client.PostAsync("/ui/widgets/sales.customer-details", new FormUrlEncodedContent(new Dictionary<string, string>()));
        Assert.That(post.StatusCode, Is.AnyOf(HttpStatusCode.BadRequest, HttpStatusCode.MethodNotAllowed));
    }

    [Test]
    public async Task Registry_bounds_pages_preserves_search_and_never_evaluates_widget_callbacks()
    {
        await using var factory = new DerpWebApiTests.DerpWebApplicationFactory();
        await using var host = factory.WithWebHostBuilder(b => b.ConfigureServices(s => {
            for (var i = 0; i < 52; i++)
                s.AddSingleton(WidgetDefinition.Create<IMetadataOnlyContext, object, MustNotLoad>(
                    $"test.metadata-only.{i:000}", $"Metadata-only {i:000}", "DERP.UserInterfaceManagement", "/Views/Test.cshtml", "BusinessReadNotAllowed", ["main"],
                    _ => throw new InvalidOperationException("No resource evaluation."), requiredFeature: "not-enabled",
                    applicable: _ => throw new InvalidOperationException("No applicability evaluation.")));
        }));
        using var client = host.CreateClient();
        var overview = await client.GetStringAsync("/ui");
        Assert.That(overview, Does.Contain("Open screens").And.Contain("Open widgets").And.Contain("Open screen templates")
            .And.Contain("Open workspace navigation").And.Contain("/documentation/modules"));
        var html = await client.GetStringAsync("/ui/widgets?Search=Metadata-only");
        Assert.That(html.Split("data-widget-definition=").Length - 1, Is.EqualTo(50));
        Assert.That(html, Does.Contain("Next widgets").And.Contain("Disabled"));
        html = await client.GetStringAsync("/ui/widgets?Search=Metadata-only&PageNumber=2");
        Assert.That(html.Split("data-widget-definition=").Length - 1, Is.EqualTo(2));
        Assert.That(html, Does.Contain("Search=Metadata-only").And.Contain("PageNumber=1").And.Contain("Previous widgets").And.Not.Contain("Next widgets"));
        html = await client.GetStringAsync("/ui/widgets/test.metadata-only.000");
        Assert.That(html, Does.Contain("No code-defined placements.").And.Contain("Context-dependent"));
    }

    [Test]
    public async Task Registry_and_detail_require_screen_layout_read_permission()
    {
        await using var factory = new DerpWebApiTests.DerpWebApplicationFactory();
        await using var host = factory.WithWebHostBuilder(b => b.ConfigureServices(s => {
            s.RemoveAll<IOperationAuthorizer>(); s.AddSingleton<IOperationAuthorizer, DeniedReader>();
        }));
        using var client = host.CreateClient();
        using var overview = await client.GetAsync("/ui");
        Assert.That(overview.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(overview.Headers.CacheControl?.NoStore, Is.True);
        var html = await overview.Content.ReadAsStringAsync();
        Assert.That(html, Does.Contain("No presentation tools are available with your current permissions.")
            .And.Not.Contain("Open widgets").And.Not.Contain("Open screens").And.Not.Contain("Open workspace navigation"));
        foreach (var path in new[] { "/ui/widgets", "/ui/widgets/sales.customer-details", "/ui/widgets/unknown" })
        {
            using var denied = await client.GetAsync(path);
            Assert.That(denied.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        }
    }
}
