using System.Net;
using System.Text.RegularExpressions;

namespace DERP.Web.Tests;

public sealed partial class WebWriteTests
{
    [Test]
    public async Task Sales_item_picker_shows_atp_stock_and_receipts_and_retains_selection_on_error()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var customer = "ATP-C-" + suffix; var item = "ATP-I-" + suffix;
        await Master("customers", customer, "ATP customer");
        await Master("items", item, "ATP item");
        var sale = await Create("/order-to-cash/orders/new", new()
        {
            ["Input.PartnerNumber"] = customer, ["Input.Date"] = "2026-01-15"
        });
        var html = await Get(sale);
        Assert.That(WebUtility.HtmlDecode(html), Does.Contain("0 EA on hand · ATP now 0 · 0 on order"));
        Assert.That(html, Does.Contain("Available to promise (ATP)").And.Contain("not customer delivery dates"));
        Assert.That(html, Does.Contain("class=\"item-picker\"").And.Contain("<selectedcontent></selectedcontent>")
            .And.Contain("item-picker__quantities").And.Contain("On hand:").And.Contain("ATP now:").And.Contain("On order:"));
        using var response = await Post(sale, new()
        {
            ["Input.CommandId"] = Guid.NewGuid().ToString(), ["Input.Action"] = "AddLine",
            ["Input.ItemNumber"] = item, ["Input.Quantity"] = "invalid", ["Input.Price"] = "7"
        });
        var returned = await response.Content.ReadAsStringAsync();
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(Regex.Match(returned, $"""<option(?=[^>]*value="{item}")(?=[^>]*selected)[^>]*>""").Success, Is.True);
        Assert.That(returned, Does.Contain("data-atp-dates").And.Contain("sales-line-availability.js"));
    }
}
