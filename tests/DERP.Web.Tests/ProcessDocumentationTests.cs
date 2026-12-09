using System.Net;
using System.Text.RegularExpressions;

namespace DERP.Web.Tests;

public sealed class ProcessDocumentationTests
{
    [TestCase(false, "Assisted")]
    [TestCase(true, "Independent")]
    [TestCase(true, "Guided")]
    public async Task Documentation_has_independent_process_pages_without_guided_presentation_or_database(bool enabled, string mode)
    {
        await using var factory = new DerpWebApiTests.DerpWebApplicationFactory(new Dictionary<string, string?>
        {
            ["Processes:Enabled"] = enabled.ToString(), ["Processes:LearningMode"] = mode,
            ["ConnectionStrings:Derp"] = "Host=127.0.0.1;Port=1;Database=unavailable;Username=none;Password=none;Timeout=1"
        });
        using var client = factory.CreateClient();
        var hub = await client.GetStringAsync("/documentation");
        Assert.That(hub, Does.Contain("Order to Cash (OTC)").And.Contain("Procure to Pay (PTP)")
            .And.Contain("href=\"/documentation/processes/order-to-cash\"")
            .And.Contain("href=\"/documentation/processes/procure-to-pay\"")
            .And.Not.Contain("/documentation/processes#"));
        var index = await client.GetStringAsync("/documentation/processes");
        Assert.That(index, Does.Not.Contain("class=\"process-map\"").And.Not.Contain("Create sales order"));
        var keys = new[] { "order-to-cash", "procure-to-pay", "expense-bills", "return-to-refund" };
        foreach (var key in keys)
        {
            Assert.That(Regex.Matches(index, $"id=\"{key}\"").Count, Is.EqualTo(1), "Old fragment bookmarks land on a linked index entry.");
            Assert.That(index, Does.Contain($"href=\"/documentation/processes/{key}\""));
            var html = await client.GetStringAsync("/documentation/processes/" + key);
            var main = html[html.IndexOf("<main", StringComparison.Ordinal)..html.IndexOf("</main>", StringComparison.Ordinal)];
            Assert.That(main, Does.Contain("<h1>").And.Contain("Business process library")
                .And.Contain("does not create or post a document").And.Contain("not persisted learning sessions")
                .And.Not.Contain("<form").And.Not.Contain("aria-current=\"step\""));
            Assert.That(Regex.Matches(main, "class=\"process-map\"").Count, Is.EqualTo(1));
            Assert.That(html.Contains("Guided presentation is off", StringComparison.Ordinal), Is.EqualTo(!enabled || mode == "Independent"));
            var expected = key switch
            {
                "order-to-cash" => "href=\"/order-to-cash/orders/new\"",
                "procure-to-pay" => "href=\"/procure-to-pay/orders/new\"",
                "expense-bills" => "href=\"/procure-to-pay/invoices/new\"",
                _ => "Return operations are not implemented."
            };
            Assert.That(main, Does.Contain(expected));
        }
        Assert.That((await client.GetAsync("/documentation/processes/unknown")).StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        var visible = enabled && mode != "Independent";
        using var runtime = await client.GetAsync("/processes");
        Assert.That(runtime.StatusCode, Is.EqualTo(visible ? HttpStatusCode.OK : HttpStatusCode.NotFound));
        if (visible)
            Assert.That(await runtime.Content.ReadAsStringAsync(), Does.Contain("href=\"/documentation/processes/order-to-cash\"")
                .And.Contain("href=\"/order-to-cash/orders/new\""));
    }
}
