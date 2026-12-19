using System.Net;
using System.Text.RegularExpressions;
using DERP.Abstractions;
using DERP.Web.UserInterfaceManagement;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DERP.Web.Tests;

public sealed class WorkspaceDirectoryWebTests
{
    [Test]
    public async Task Directory_covers_all_routes_ignores_membership_and_searches_encoded_page_metadata()
    {
        await using var factory = new DerpWebApiTests.DerpWebApplicationFactory();
        using var client = factory.CreateClient();
        var html = await client.GetStringAsync("/pages");
        foreach (var destination in new NavigationRegistry().All.Where(d => d.Feature is null))
            Assert.That(html, Does.Contain(WebUtility.HtmlEncode(destination.Label)), destination.Id);
        Assert.That(html, Does.Contain("/master-data/customers").And.Contain("/order-to-cash/orders").And.Contain("/sales/orders"));
        var filtered = await client.GetStringAsync("/pages?Search=vendor&Category=Purchasing%20%26%20Payables");
        var main = filtered[(filtered.IndexOf("<h1>All pages", StringComparison.Ordinal))..];
        Assert.That(main, Does.Contain("Vendor invoices").And.Not.Contain(">Customer invoices</a>"));
        Assert.That(await client.GetStringAsync("/pages?Search=%3Cscript%3E"), Does.Contain("No pages match").And.Not.Contain("<script>"));
        using var tooLong = await client.GetAsync("/pages?Search=" + new string('a',201));
        Assert.That(tooLong.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        var settings = await client.GetStringAsync("/settings");
        Assert.That(settings, Does.Contain("href=\"/ui\"").And.Contain("User interface management").And.Contain("/settings/email"));
    }
    [Test]
    public async Task Warehouse_interface_report_is_searchable_and_linked_from_all_pages()
    {
        await using var factory = new DerpWebApiTests.DerpWebApplicationFactory();
        using var client = factory.CreateClient();
        var html = await client.GetStringAsync("/pages?Search=warehouse&Category=Inventory%20%26%20Warehouse");
        const string route = "/documentation/modules/warehouse-execution/interfaces";
        Assert.That(html, Does.Contain($"href=\"{route}\">Warehouse interface coverage</a>")
            .And.Contain(">Warehouse execution</a>"));
        Assert.That(await client.GetStringAsync(route), Does.Contain("Operation interface matrix"));

        await using var restricted = factory.WithWebHostBuilder(b => b.ConfigureServices(services =>
            services.AddSingleton<IOperationAuthorizer, NoModuleReader>()));
        using var restrictedClient = restricted.CreateClient();
        Assert.That(await restrictedClient.GetStringAsync("/pages?Search=warehouse"), Does.Not.Contain(route));
        using var denied = await restrictedClient.GetAsync(route);
        Assert.That(denied.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    private sealed class NoModuleReader : IOperationAuthorizer
    {
        public Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken cancellationToken = default) =>
            Task.FromResult(operation != DERP.ModuleManagement.ModuleQueries.ReadPermission);
    }

    [Test]
    public async Task Settings_consolidates_presentation_tools_in_the_management_hub()
    {
        await using var factory = new DerpWebApiTests.DerpWebApplicationFactory();
        using var client = factory.CreateClient();
        var settings = await client.GetStringAsync("/settings");
        var content = settings[settings.IndexOf("<h1>Settings</h1>", StringComparison.Ordinal)..];
        Assert.That(SettingsSection(content, "presentation"), Does.Contain("<h2 id=\"settings-presentation\">Presentation</h2>")
            .And.Contain("href=\"/ui\"").And.Contain("User interface management"));
        var hub = await client.GetStringAsync("/ui");
        Assert.That(hub, Does.Contain("<h1 class=\"entity-identity__title\">User interface management</h1>"));
        foreach (var path in new[] { "/ui/capabilities", "/ui/screens", "/ui/templates", "/ui/widgets", "/settings/workspaces" })
        {
            Assert.That(content, Does.Not.Contain("href=\"" + path + "\""), path + " belongs inside the hub.");
            Assert.That(hub, Does.Contain("href=\"" + path + "\""), path + " remains accessible.");
        }
    }

    [Test]
    public async Task Settings_lists_work_as_roles_under_presentation_and_the_route_shows_the_catalog()
    {
        await using var factory = new DerpWebApiTests.DerpWebApplicationFactory();
        using var client = factory.CreateClient();
        var settings = await client.GetStringAsync("/settings");
        var presentation = SettingsSection(settings, "presentation");
        Assert.That(presentation, Does.Contain("""href="/settings/roles">Work as roles</a>"""));

        using var response = await client.GetAsync("/settings/roles");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(response.Headers.CacheControl?.NoStore, Is.True);
        var html = await response.Content.ReadAsStringAsync();
        foreach (var role in ErpRoles.All)
        {
            var row = Regex.Match(html, $"""<th scope="row">{Regex.Escape(WebUtility.HtmlEncode(role.Name))}</th>.*?</tr>""", RegexOptions.Singleline).Value;
            var starter = DERP.UserInterfaceManagement.WorkspaceNavigationRegistry.StarterForRole(role.Id);
            Assert.That(row, Does.Contain(WebUtility.HtmlEncode(role.Responsibility))
                .And.Contain($"href=\"/settings/workspaces/{starter}\"")
                .And.Not.Contain("(fallback)"), role.Id);
        }
    }

    [TestCase("accounting", "/settings/payment-terms", "/settings/sales-posting", "/settings/purchase-posting", "/settings/purchase-invoices", "/settings/tax")]
    [TestCase("shipping", "/settings/ship-via", "/settings/freight", "/settings/freight/fedex")]
    [TestCase("system", "/settings/email", "/llm", "/configuration")]
    public async Task Settings_groups_destinations_by_task(string section, params string[] paths)
    {
        await using var factory = new DerpWebApiTests.DerpWebApplicationFactory();
        using var client = factory.CreateClient();
        var html = await client.GetStringAsync("/settings");
        var group = SettingsSection(html, section);
        Assert.That(Regex.Matches(group, "href=\"([^\"]+)\"").Select(match => match.Groups[1].Value), Is.EqualTo(paths));
    }

    private static string SettingsSection(string html, string id) =>
        Regex.Match(html, $"""<section[^>]* aria-labelledby="settings-{id}"[^>]*>.*?</section>""", RegexOptions.Singleline).Value;

    private sealed class NoWorkspaceReader : IOperationAuthorizer
    {
        public Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken cancellationToken = default) =>
            Task.FromResult(operation != "ReadWorkspaceNavigation");
    }

    [Test]
    public async Task Settings_hides_roles_and_direct_load_requires_workspace_read_access()
    {
        await using var factory = new DerpWebApiTests.DerpWebApplicationFactory();
        await using var host = factory.WithWebHostBuilder(b => b.ConfigureServices(services =>
        {
            services.RemoveAll<IOperationAuthorizer>();
            services.AddSingleton<IOperationAuthorizer, NoWorkspaceReader>();
        }));
        using var client = host.CreateClient();
        Assert.That(await client.GetStringAsync("/settings"), Does.Not.Contain("href=\"/settings/roles\""));
        using var response = await client.GetAsync("/settings/roles");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    [Test]
    public async Task Navigation_follows_work_as_and_ignores_the_obsolete_workspace_cookie()
    {
        await using var factory = new DerpWebApiTests.DerpWebApplicationFactory();
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("Cookie", "derp.workspace-role=accounting; derp.navigation-workspace=11111111-1111-4111-8111-111111111111");
        var html = await client.GetStringAsync("/pages");
        var navigation = System.Text.RegularExpressions.Regex.Match(html, """<nav class="workspace-nav".*?</nav>""", System.Text.RegularExpressions.RegexOptions.Singleline).Value;
        Assert.That(navigation, Does.Contain(">Finance</p>").And.Contain(">Journals</a>").And.Not.Contain("workspaceId").And.Not.Contain("Apply workspace"));
        using var oldEndpoint = await client.PostAsync("/workspace/select", new FormUrlEncodedContent(new Dictionary<string,string>()));
        Assert.That(oldEndpoint.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }
}
