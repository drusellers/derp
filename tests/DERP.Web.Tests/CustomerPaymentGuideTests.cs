using System.Net;
using System.Text.RegularExpressions;

namespace DERP.Web.Tests;

public sealed class CustomerPaymentGuideTests
{
    [Test]
    public async Task Customer_payment_guide_is_read_only_and_all_learning_anchors_exist_without_database()
    {
        await using var factory = new DerpWebApiTests.DerpWebApplicationFactory(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Derp"] = "Host=127.0.0.1;Port=1;Database=unavailable;Username=none;Password=none;Timeout=1"
        });
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/order-to-cash/learn/customer-payments");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var html = await response.Content.ReadAsStringAsync();
        var main = Regex.Match(html, "<main\\b[\\s\\S]*?</main>").Value;
        foreach (var anchor in new[] { "customer-receipt", "payment-steps", "payment-terms", "worked-example", "fulfillment-handoff", "next-steps" })
        {
            Assert.That(Regex.Matches(main, $"id=\"{anchor}\"").Count, Is.EqualTo(1));
            Assert.That(main, Does.Contain($"href=\"#{anchor}\""));
        }
        Assert.That(main, Does.Not.Contain("<form").And.Not.Contain("<button"));
        Assert.That(main, Does.Contain("Record customer receipt").And.Contain("Post customer receipt")
            .And.Contain("Assign to order").And.Contain("Apply to invoice").And.Contain("550.00 / 550.00")
            .And.Contain("These actions do not charge a card")
            .And.Contain("Now change roles").And.Contain("not a login, permission change or approval to ship")
            .And.Contain("it does not reserve stock or record a shipment"));
        foreach (var path in new[] { "/order-to-cash/orders", "/order-to-cash/receipts", "/order-to-cash/invoices" })
            Assert.That(main, Does.Contain($"href=\"{path}\""));
    }
}
