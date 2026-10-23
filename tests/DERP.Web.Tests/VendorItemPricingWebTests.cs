using System.Net;
using DERP.Migrations;
using DERP.Purchasing;
using Microsoft.EntityFrameworkCore;

namespace DERP.Web.Tests;

public sealed partial class WebWriteTests
{
    [Test]
    public async Task Vendor_item_setup_defaults_PO_prices_preserves_overrides_and_detects_stale_catalog_edits()
    {
        var vendorPath = await Master("vendors", "PRICE-V", "Price vendor");
        var itemPath = await Master("items", "PRICE-I", "Price item");
        await Master("items", "UNLISTED-I", "Unlisted item");
        Assert.That(await Get(vendorPath), Does.Contain("VendorNumber=PRICE-V"));
        Assert.That(await Get(itemPath), Does.Contain("ItemNumber=PRICE-I"));
        await Supplier("PRICE-V", "PRICE-I", "12.3456");
        const string pair = "/procure-to-pay/supplier-items?ItemNumber=PRICE-I&VendorNumber=PRICE-V";
        var catalog = await Get(pair);
        var version = Hidden(catalog, "Input.ExpectedVersion");
        Assert.That(version, Is.Not.EqualTo(Guid.Empty.ToString()));
        Assert.That(catalog, Does.Contain("Review demo values").And.Contain("12.3456"));
        Assert.That(await Get("/procure-to-pay/supplier-items?VendorNumber=PRICE-V"), Does.Contain("PRICE-I"));
        var draft = await Create("/procure-to-pay/orders/new", new() { ["Input.PartnerNumber"] = "PRICE-V", ["Input.Date"] = "2026-01-15" });
        var html = await Get(draft);
        Assert.That(html, Does.Contain("DEMO-PRICE-I").And.Contain("Select an item supplied by this vendor"));
        Assert.That(html, Does.Not.Contain("UNLISTED-I"));
        await OrderAction(draft, "AddLine", new() { ["Input.ItemNumber"] = "PRICE-I", ["Input.Quantity"] = "2", ["Input.Price"] = "" });
        await using var db = new PurchasingDbContext(ModuleContexts.Options<PurchasingDbContext>("purchasing", connectionString));
        var orderId = Guid.Parse(draft.Split('/').Last());
        var line = await db.PurchaseOrderLines.AsNoTracking().SingleAsync(l => l.PurchaseOrderId == orderId);
        Assert.That(line.UnitCost, Is.EqualTo(12.3456m));
        var fields = new Dictionary<string, string>
        {
            ["Input.ItemNumber"] = "PRICE-I", ["Input.VendorNumber"] = "PRICE-V", ["Input.UnitPrice"] = "99",
            ["Input.VendorItemNumber"] = "REAL-SKU", ["Input.LeadTimeDays"] = "3", ["Input.IsPreferred"] = "true",
            ["Input.ExpectedVersion"] = version,
        };
        using (var saved = await Post(pair, fields)) await AssertRedirect(saved);
        using (var stale = await Post(pair, fields))
        {
            Assert.That(stale.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
            Assert.That(await stale.Content.ReadAsStringAsync(), Does.Contain("Reload the page"));
        }
        line = await db.PurchaseOrderLines.AsNoTracking().SingleAsync(l => l.Id == line.Id);
        Assert.That(line.UnitCost, Is.EqualTo(12.3456m));
        Assert.That(line.VendorItemNumber, Is.EqualTo("DEMO-PRICE-I"));
        var change = await Get(draft + "?operation=ChangeLine");
        Assert.That(change, Does.Contain("value=\"12.3456\""));
        await OrderAction(draft, "ChangeLine", new() { ["Input.LineNumber"] = "1", ["Input.Quantity"] = "3", ["Input.Price"] = "0" });
        Assert.That((await db.PurchaseOrderLines.AsNoTracking().SingleAsync(l => l.Id == line.Id)).UnitCost, Is.Zero);
        var command = Guid.NewGuid().ToString();
        using var invalid = await Post(draft, new()
        {
            ["Input.Action"] = "AddLine", ["Input.CommandId"] = command, ["Input.ItemNumber"] = "PRICE-I",
            ["Input.Quantity"] = "0", ["Input.Price"] = "7.25",
        });
        var invalidHtml = await invalid.Content.ReadAsStringAsync();
        Assert.That(invalidHtml, Does.Contain("value=\"7.25\"").And.Contain(command).And.Contain("selected=\"selected\""));
    }
}
