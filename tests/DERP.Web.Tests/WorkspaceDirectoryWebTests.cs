using System.Net;
using DERP.Web.UserInterfaceManagement;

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
    public async Task Settings_consolidates_presentation_tools_in_the_management_hub()
    {
        await using var factory = new DerpWebApiTests.DerpWebApplicationFactory();
        using var client = factory.CreateClient();
        var settings = await client.GetStringAsync("/settings");
        var content = settings[settings.IndexOf("<h1>Settings</h1>", StringComparison.Ordinal)..];
        Assert.That(content, Does.Contain("<h2>Presentation</h2>").And.Contain("href=\"/ui\"").And.Contain("User interface management"));
        var hub = await client.GetStringAsync("/ui");
        Assert.That(hub, Does.Contain("<h1 class=\"entity-identity__title\">User interface management</h1>"));
        foreach (var path in new[] { "/ui/capabilities", "/ui/screens", "/ui/templates", "/ui/widgets", "/settings/workspaces" })
        {
            Assert.That(content, Does.Not.Contain("href=\"" + path + "\""), path + " belongs inside the hub.");
            Assert.That(hub, Does.Contain("href=\"" + path + "\""), path + " remains accessible.");
        }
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
