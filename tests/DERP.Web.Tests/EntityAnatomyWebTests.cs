using System.Net;
using DERP.Abstractions;
using DERP.Web.UserInterfaceManagement;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DERP.Web.Tests;

public sealed partial class WebWriteTests
{
    [Test]
    public async Task Entity_anatomy_customer_has_controlled_identity_regions_sections_and_native_module_tabs()
    {
        var path = CustomerTabPath(await Master("customers", null, "Entity anatomy"));
        await using var host = RoleTraceHost(); using var browser = RoleBrowser(host);
        var overview = await RoleTrace(browser, path);
        Assert.That(overview.Html, Does.Contain("data-screen-template=\"master\"").And.Contain("data-region-key=\"breadcrumb\"")
            .And.Contain("data-region-key=\"identity\"").And.Contain("data-region-key=\"actions\"").And.Contain("data-region-key=\"summary\"")
            .And.Contain("data-region-key=\"navigation\"").And.Contain("data-region-key=\"main\"").And.Contain("data-region-key=\"aside\"")
            .And.Contain("data-section-key=\"general-information\"").And.Contain("data-section-key=\"record-information\""));
        Assert.That(overview.Html, Does.Contain("data-view-kind=\"configurable\"").And.Contain("Configurable view · Role layout"));
        Assert.That(overview.Trace.TabKey, Is.EqualTo("overview"));
        Assert.That(overview.Trace.Sql!.CommandCount, Is.EqualTo(4));
        Assert.That(overview.Trace.Decisions.Select(d => d.WidgetKey), Does.Not.Contain("sales.customer-open-orders"));
        // Selecting Sales' tab composes only its contribution; no AR or saved-layout probe is performed.
        var orders = await RoleTrace(browser, path, "&tab=orders&filter=a&filter=b");
        Assert.That(orders.Html, Does.Contain("data-view-kind=\"static\"").And.Contain("Code-defined layout").And.Not.Contain("Edit role layout"));
        Assert.That(orders.Trace.TabKey, Is.EqualTo("orders")); Assert.That(orders.Trace.LayoutKey, Is.EqualTo("code.tab.orders"));
        Assert.That(orders.Trace.Sql!.CommandCount, Is.EqualTo(3));
        Assert.That(orders.Trace.Decisions.Select(d => d.WidgetKey), Is.EqualTo(new[] { "sales.customer-open-orders" }));
        Assert.That(orders.Html, Does.Contain("No open sales orders for this customer.").And.Not.Contain("AR terms and credit")
            .And.Contain("tab=overview").And.Contain("filter=a&amp;filter=b").And.Not.Contain("role=\"tablist\""));
        await using var noArHost = RoleTraceHost(s => { s.RemoveAll<IOperationAuthorizer>(); s.AddSingleton<IOperationAuthorizer, ArMustNotBeAuthorized>(); });
        using var noAr = RoleBrowser(noArHost);
        Assert.That((await RoleTrace(noAr, path, "&tab=orders")).Trace.Decisions.Single().WidgetKey, Is.EqualTo("sales.customer-open-orders"));
    }

    [Test]
    public async Task Entity_anatomy_tabs_fail_closed_for_disabled_denied_unknown_and_repeated_selection()
    {
        var path = CustomerTabPath(await Master("customers", null, "Restricted tabs"));
        await using var deniedHost = RoleTraceHost(s => { s.RemoveAll<IOperationAuthorizer>(); s.AddSingleton<IOperationAuthorizer, DenyCustomerOrders>(); });
        using var denied = RoleBrowser(deniedHost);
        Assert.That((await RoleTrace(denied, path)).Html, Does.Not.Contain("tab=orders"));
        using (var forced = await denied.GetAsync(path + "/detail?tab=orders")) Assert.That(forced.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        await using var disabledHost = RoleTraceHost(s => { s.RemoveAll<UiFeature>(); s.AddSingleton(new UiFeature("customers")); s.AddSingleton(new UiFeature("receivables")); });
        using var disabled = RoleBrowser(disabledHost);
        Assert.That((await RoleTrace(disabled, path)).Html, Does.Not.Contain("tab=orders"));
        using (var forced = await disabled.GetAsync(path + "/detail?tab=orders")) Assert.That(forced.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        foreach (var query in new[] { "?tab=orders&tab=overview", "?tab=" })
        {
            using var bad = await client.GetAsync(path + "/detail" + query);
            Assert.That(bad.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        }
        using var unknown = await client.GetAsync(path + "/detail?tab=not-installed");
        Assert.That(unknown.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    [Test]
    public async Task Entity_anatomy_editor_moves_widgets_to_aside_and_summary_without_new_persistence_types()
    {
        var path = CustomerTabPath(await Master("customers", null, "Aside layout"));
        var editor = path + "/detail/layout";
        var form = EditorForm(await client.GetStringAsync(editor));
        form["Input.Rows[1].RegionKey"] = "aside";
        using (var saved = await EditorPost(editor, form)) Assert.That(saved.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        var html = await client.GetStringAsync(path + "/detail");
        var aside = html.IndexOf("data-region-key=\"aside\"", StringComparison.Ordinal);
        Assert.That(html.IndexOf("data-widget-key=\"receivables.customer-terms\"", StringComparison.Ordinal), Is.GreaterThan(aside));
        form = EditorForm(await client.GetStringAsync(editor)); form["Input.Rows[1].RegionKey"] = "summary";
        using (var saved = await EditorPost(editor, form)) Assert.That(saved.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        html = await client.GetStringAsync(path + "/detail");
        Assert.That(html.IndexOf("data-widget-key=\"receivables.customer-terms\"", StringComparison.Ordinal),
            Is.LessThan(html.IndexOf("data-region-key=\"navigation\"", StringComparison.Ordinal)));
    }
}
