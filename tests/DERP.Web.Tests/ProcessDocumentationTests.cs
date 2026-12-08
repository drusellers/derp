using System.Net;
using System.Text.RegularExpressions;

namespace DERP.Web.Tests;

public sealed class ProcessDocumentationTests
{
    [TestCase(false, "Assisted")]
    [TestCase(true, "Independent")]
    [TestCase(true, "Guided")]
    public async Task Documentation_exposes_process_maps_and_real_entry_points_without_requiring_guided_presentation(bool enabled, string mode)
    {
        await using var factory = new DerpWebApiTests.DerpWebApplicationFactory(new Dictionary<string, string?>
        {
            ["Processes:Enabled"] = enabled.ToString(), ["Processes:LearningMode"] = mode,
            ["ConnectionStrings:Derp"] = "Host=127.0.0.1;Port=1;Database=unavailable;Username=none;Password=none;Timeout=1"
        });
        using var client = factory.CreateClient();
        var hub = await client.GetStringAsync("/documentation");
        Assert.That(hub, Does.Contain("Order to Cash (OTC)").And.Contain("Procure to Pay (PTP)")
            .And.Contain("href=\"/documentation/processes#order-to-cash\"")
            .And.Contain("href=\"/documentation/processes#procure-to-pay\""));
        using var response = await client.GetAsync("/documentation/processes");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var html = await response.Content.ReadAsStringAsync();
        foreach (var key in new[] { "order-to-cash", "procure-to-pay", "expense-bills", "return-to-refund" })
            Assert.That(Regex.Matches(html, $"id=\"{key}\"").Count, Is.EqualTo(1));
        Assert.That(html, Does.Contain("href=\"/order-to-cash/orders/new\"").And.Contain("href=\"/order-to-cash/orders\"")
            .And.Contain("href=\"/procure-to-pay/orders/new\"").And.Contain("href=\"/procure-to-pay/orders\"")
            .And.Contain("href=\"/procure-to-pay/invoices/new\"").And.Contain("Create sales order").And.Contain("Create purchase order"));
        Assert.That(html, Does.Contain("does not create or post a document").And.Contain("not persisted learning sessions")
            .And.Not.Contain("aria-current=\"step\""));
        var main = html[html.IndexOf("<h1>Business processes", StringComparison.Ordinal)..html.IndexOf("</main>", StringComparison.Ordinal)];
        Assert.That(main, Does.Not.Contain("<form"), "Learning entry points must navigate, not issue business commands.");
        var visible = enabled && mode != "Independent";
        Assert.That(html.Contains("Guided presentation is off", StringComparison.Ordinal), Is.EqualTo(!visible));
        using var runtime = await client.GetAsync("/processes");
        Assert.That(runtime.StatusCode, Is.EqualTo(visible ? HttpStatusCode.OK : HttpStatusCode.NotFound));
        if (visible)
        {
            var learning = await runtime.Content.ReadAsStringAsync();
            Assert.That(learning, Does.Contain("href=\"/order-to-cash/orders/new\"").And.Contain("href=\"/procure-to-pay/orders/new\""));
        }
    }
}
