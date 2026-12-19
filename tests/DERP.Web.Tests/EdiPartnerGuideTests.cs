using System.Net;
using System.Text.RegularExpressions;

namespace DERP.Web.Tests;

public sealed class EdiPartnerGuideTests
{
    [Test]
    public async Task Partner_guide_is_read_only_and_anchors_resolve_without_database()
    {
        await using var factory = new DerpWebApiTests.DerpWebApplicationFactory(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Derp"] = "Host=127.0.0.1;Port=1;Database=unavailable;Username=none;Password=none;Timeout=1"
        });
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/edi/learn/trading-partners");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var main = Regex.Match(await response.Content.ReadAsStringAsync(), "<main\\b[\\s\\S]*?</main>").Value;
        foreach (var anchor in new[] { "purpose", "business-relationship", "profile-labels", "identifiers", "envelope-agreement", "worked-example", "next-steps" })
        {
            Assert.That(Regex.Matches(main, $"id=\"{anchor}\"").Count, Is.EqualTo(1));
            Assert.That(main, Does.Contain($"href=\"#{anchor}\""));
        }
        Assert.That(main, Does.Not.Contain("<form").And.Not.Contain("<button"));
        Assert.That(main, Does.Contain("once linked, the vendor cannot be reassigned")
            .And.Contain("does not become the ISA or GS identifier").And.Contain("fixed demonstration control numbers")
            .And.Contain("does not rename the vendor master").And.Contain("does not enable delivery"));
        foreach (var path in new[] { "/edi", "/edi/partners", "/documentation/edi/x12-document-support", "/master-data/vendors", "/procure-to-pay/orders" })
            Assert.That(main, Does.Contain($"href=\"{path}\""));
    }
}
