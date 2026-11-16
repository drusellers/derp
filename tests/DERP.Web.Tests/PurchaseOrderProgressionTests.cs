using System.Text.RegularExpressions;

namespace DERP.Web.Tests;

public sealed partial class WebWriteTests
{
    [Test]
    public async Task Purchase_line_edits_stay_at_lines_and_payment_precedes_receiving()
    {
        var number = "MARCH-" + Guid.NewGuid().ToString("N")[..8];
        await Master("vendors", number, "Progression vendor");
        await Master("items", number, "Progression item");
        await Supplier(number, number, "5");
        var path = await Create("/procure-to-pay/orders/new", new()
        {
            ["Input.PartnerNumber"] = number, ["Input.Date"] = "2026-01-15"
        });
        var target = await OrderAction(path, "AddLine", new()
        {
            ["Input.ItemNumber"] = number, ["Input.Quantity"] = "2"
        });
        Assert.That(target, Does.EndWith("#add-line-title").And.Not.Contain("#order-workspace"));
        var html = await Get(target);
        var addLineSection = Regex.Match(html, """<section\b[^>]*aria-labelledby="add-line-title".*?</section>""", RegexOptions.Singleline).Value;
        Assert.That(addLineSection, Does.Contain("""role="status">Draft line added.</p>"""));
        Assert.That(html, Does.Not.Contain("Order action completed."));
        Assert.That(Regex.Matches(html, "Draft line added[.]").Count, Is.EqualTo(1));
        Assert.That(await Get(path), Does.Not.Contain("Draft line added."));
        Assert.That(html.IndexOf("id=\"add-line-title\"", StringComparison.Ordinal),
            Is.LessThan(html.IndexOf("id=\"payment-terms-title\"", StringComparison.Ordinal)));
        Assert.That(html, Does.Contain("Now put on your Accounts payable hat")
            .And.Not.Contain("id=\"fulfillment-handoff\"").And.Not.Contain("id=\"order-logistics-title\""));
        Assert.That(Regex.Matches(html, "id=\"order-workspace\"").Count, Is.EqualTo(1));

        await OrderAction(path, "Submit");
        html = await Get(path);
        Assert.That(html, Does.Contain("Purchasing → Accounts payable")
            .And.Not.Contain("id=\"fulfillment-handoff\""));
    }
}
