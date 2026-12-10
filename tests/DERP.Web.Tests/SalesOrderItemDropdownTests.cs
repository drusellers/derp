using System.Net;
using System.Text.RegularExpressions;

namespace DERP.Web.Tests;

public sealed partial class WebWriteTests
{
    [TestCase(null, "10.00")]
    [TestCase("", "10.00")]
    [TestCase("0", "0.00")]
    [TestCase("7", "14.00")]
    public async Task Sales_draft_price_defaults_to_catalog_but_preserves_explicit_overrides(string? price, string total)
    {
        await Master("customers", "PRICE-PICK-C", "Price picker customer");
        await Master("items", "PRICE-PICK-I", "Price picker item");
        var document = await Create("/sales/orders/new", new()
        {
            ["Input.PartnerNumber"] = "PRICE-PICK-C", ["Input.Date"] = "2026-01-15"
        });
        var path = document + "/edit";
        var html = await Get(path);
        var fields = new Dictionary<string, string>
        {
            ["Input.CommandId"] = Hidden(html, "Input.CommandId"),
            ["Input.ExpectedVersion"] = Hidden(html, "Input.ExpectedVersion"),
            ["Input.Date"] = "2026-01-15",
            ["Input.Lines[0].ItemNumber"] = "PRICE-PICK-I",
            ["Input.Lines[0].Quantity"] = "2"
        };
        if (price is not null) fields["Input.Lines[0].Price"] = price;
        using (var staged = await Post(path + "?handler=Rows", fields))
        {
            html = await staged.Content.ReadAsStringAsync();
            var expected = string.IsNullOrEmpty(price) ? "5" : price;
            Assert.That(html, Does.Match($"""<input(?=[^>]*name="Input.Lines\[0\].Price")(?=[^>]*value="{expected}(?:\.0+)?")[^>]*>"""));
            Assert.That(html, Does.Match("""data-unit-price="5(?:\.0+)?" """.Trim()).And.Contain("sales-draft-editor.js"));
        }
        using (var saved = await Post(path, fields)) await AssertRedirect(saved);
        Assert.That(await Get(document), Does.Contain(total));
        html = await Get(path);
        Assert.That(html, Does.Contain("Item fixed on saved lines"));
    }

    [Test]
    public async Task Sales_draft_item_picker_preserves_staged_selection_and_keeps_saved_items_fixed()
    {
        await Master("customers", "PICK-C", "Picker customer");
        await Master("items", "PICK-I", "Picker item");
        var document = await Create("/sales/orders/new", new()
        {
            ["Input.PartnerNumber"] = "PICK-C", ["Input.Date"] = "2026-01-15"
        });
        var path = document + "/edit";
        var html = await Get(path);
        var fields = new Dictionary<string, string>
        {
            ["Input.CommandId"] = Hidden(html, "Input.CommandId"),
            ["Input.ExpectedVersion"] = Hidden(html, "Input.ExpectedVersion"),
            ["Input.Date"] = "2026-01-15"
        };
        using (var staged = await Post(path + "?handler=Rows", fields))
        {
            Assert.That(staged.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            html = await staged.Content.ReadAsStringAsync();
        }
        var select = Regex.Match(html, """<select[^>]*name="Input.Lines\[0\].ItemNumber"[^>]*>[\s\S]*?</select>""").Value;
        Assert.That(select, Does.Contain("item-picker").And.Contain("<selectedcontent>")
            .And.Contain("Select an item").And.Contain("PICK-I").And.Contain("Picker item").And.Contain("Stocking unit: EA"));
        fields["Input.Lines[0].ItemNumber"] = "PICK-I";
        fields["Input.Lines[0].Quantity"] = "2";
        fields["Input.Lines[0].Price"] = "7";
        using (var staged = await Post(path + "?handler=Rows", fields))
        {
            html = await staged.Content.ReadAsStringAsync();
            Assert.That(html, Does.Match("""<option(?=[^>]*value="PICK-I")(?=[^>]*selected)[^>]*>"""));
            Assert.That(html, Does.Contain("Input.Lines[1].ItemNumber"));
        }
        fields["Input.Date"] = "";
        using (var invalid = await Post(path, fields))
        {
            Assert.That(invalid.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            html = await invalid.Content.ReadAsStringAsync();
            Assert.That(html, Does.Match("""<option(?=[^>]*value="PICK-I")(?=[^>]*selected)[^>]*>"""));
        }
        fields["Input.Date"] = "2026-01-15";
        using (var saved = await Post(path, fields)) await AssertRedirect(saved);
        html = await Get(path);
        Assert.That(html, Does.Contain("Item fixed on saved lines").And.Contain("Picker item"));
        Assert.That(html, Does.Not.Match("""<select[^>]*name="Input.Lines\[0\].ItemNumber"""));
        Assert.That(await Get(document), Does.Contain("14.00"));
    }
}
