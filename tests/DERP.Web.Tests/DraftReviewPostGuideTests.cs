using System.Net;
using System.Text.RegularExpressions;

namespace DERP.Web.Tests;

public sealed class DraftReviewPostGuideTests
{
    [Test]
    public async Task Guide_is_read_only_database_independent_and_explains_control_limits()
    {
        await using var factory = new DerpWebApiTests.DerpWebApplicationFactory(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Derp"] = "Host=127.0.0.1;Port=1;Database=unavailable;Username=none;Password=none;Timeout=1"
        });
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/learn/draft-review-post");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var main = Regex.Match(await response.Content.ReadAsStringAsync(), "<main\\b[\\s\\S]*?</main>").Value;
        foreach (var anchor in new[] { "two-stages", "review-controls", "accounting-effects", "worked-example", "next-steps" })
        {
            Assert.That(Regex.Matches(main, $"id=\"{anchor}\"").Count, Is.EqualTo(1));
            Assert.That(main, Does.Contain($"href=\"#{anchor}\""));
        }
        Assert.That(main, Does.Not.Contain("<form").And.Not.Contain("<button"));
        Assert.That(main, Does.Contain("DERP currently allows the same actor to prepare and post")
            .And.Contain("not a database").And.Contain("both succeed or neither")
            .And.Contain("segregation of duties").And.Contain("reserve billable quantities")
            .And.Contain("does not charge a card").And.Contain("does not move cash or stock"));
        foreach (var path in new[] { "/procure-to-pay/invoices", "/procure-to-pay/payments", "/order-to-cash/invoices", "/order-to-cash/receipts" })
            Assert.That(main, Does.Contain($"href=\"{path}\""));
        var paymentGuide = await client.GetStringAsync("/order-to-cash/learn/customer-payments");
        Assert.That(paymentGuide, Does.Contain("/learn/draft-review-post#review-controls"));
    }
}
