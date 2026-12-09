using DERP.Web.Widgets.Customers;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DERP.Web.UserInterfaceManagement;
using Microsoft.Extensions.DependencyInjection;

namespace DERP.Web.Tests;

public sealed partial class WebWriteTests
{
    [Test]
    public async Task Ui_capability_pilot_identity_and_nonpilot_picker_preserve_existing_forms()
    {
        foreach (var path in new[] { "/settings/sales-posting", "/settings/purchase-posting", "/settings/purchase-invoices" })
        {
            var html = await Get(path);
            if (path == "/settings/sales-posting")
                Assert.That(html, Does.Contain("data-field-key=\"revenue-account\"").And.Contain("data-action-key=\"settings.sales-posting.save\""));
            else Assert.That(html, Does.Not.Contain("data-field-key="));
        }
    }

    [Test]
    public async Task Ui_customer_context_is_reused_reauthorized_and_tabs_resolve_without_widget_loading()
    {
        var editor = CustomerTabPath(await Master("customers", null, "UI discovery customer"));
        var id = Guid.Parse(editor.Split('/').Last());
        using var scope = factory.Services.CreateScope();
        var contexts = scope.ServiceProvider.GetRequiredService<CustomerContextAdapter>();
        var first = await contexts.ResolveCustomer(id, default);
        var second = await contexts.ResolveCustomer(id, default);
        Assert.That(second, Is.SameAs(first));
        var reads = scope.ServiceProvider.GetRequiredService<RequestDataLoader>().Snapshot();
        Assert.That(reads.Misses, Is.EqualTo(1)); Assert.That(reads.Hits, Is.EqualTo(1));
        using var tokens = JsonDocument.Parse(await client.GetStringAsync("/api/antiforgery"));
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/ui/capabilities/resolve")
        {
            Content = JsonContent.Create(new { screen = CustomerScreens.Detail, context = new { customerId = id }, tab = "orders" })
        };
        request.Headers.Add("X-CSRF-TOKEN", tokens.RootElement.GetProperty("data").GetProperty("requestToken").GetString());
        using var response = await client.SendAsync(request);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), await response.Content.ReadAsStringAsync());
        using var result = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.That(result.RootElement.GetProperty("data").GetProperty("url").GetString(), Is.EqualTo($"/master-data/customers/{id}?tab=orders"));
        var detail = await Get($"/master-data/customers/{id}");
        Assert.That(detail, Does.Contain("data-field-key=\"number\"").And.Contain("data-widget-instance="));
    }
}
