using System.Net;
using System.Text.RegularExpressions;

namespace DERP.Web.Tests;

public sealed partial class WebWriteTests
{
    [Test]
    public async Task Sales_draft_progresses_from_lines_to_delivery_and_hides_it_again_after_last_line_removed()
    {
        var number = "STAGES-" + Guid.NewGuid().ToString("N")[..8];
        await Master("customers", number, "Stage customer");
        await Master("items", number, "Stage item");
        var path = await Create("/order-to-cash/orders/new", new() { ["Input.PartnerNumber"] = number, ["Input.Date"] = "2026-01-15" });
        var empty = await Get(path);
        Assert.That(empty, Does.Contain("id=\"add-line-title\"").And.Not.Contain("id=\"order-delivery\"")
            .And.Not.Contain("id=\"logistics-title\""));
        foreach (var route in new[] { path, path + "/charges" })
            Assert.That(await Get(route), Does.Not.Contain("id=\"delivery-action-title\"").And.Not.Contain("id=\"tax-action-title\""));
        foreach (var action in new[] { "Schedule", "Ship" })
        {
            var stale = await Get(path + "?operation=" + action);
            Assert.That(stale, Does.Contain("Accept the order and satisfy its funding or credit requirements")
                .And.Not.Contain("name=\"Input.WarehouseCode\"").And.Not.Contain("value=\"Ship\"").And.Not.Contain("value=\"Schedule\""));
        }
        await OrderAction(path, "AddLine", new() { ["Input.ItemNumber"] = number, ["Input.Quantity"] = "1", ["Input.Price"] = "5" });
        var populated = await Get(path);
        Assert.That(populated.IndexOf("id=\"order-delivery\"", StringComparison.Ordinal),
            Is.GreaterThan(populated.IndexOf("id=\"add-line-title\"", StringComparison.Ordinal)));
        Assert.That(populated, Does.Contain("id=\"delivery-action-title\"").And.Not.Contain("id=\"tax-action-title\""));
        await OrderAction(path, "RemoveLine");
        Assert.That(await Get(path), Does.Not.Contain("id=\"order-delivery\""));
        Assert.That(await Get(path + "/charges"), Does.Not.Contain("id=\"delivery-action-title\""));
    }

    [TestCase("AddLine")]
    [TestCase("ChangeLine")]
    [TestCase("RemoveLine")]
    public async Task Draft_line_saves_return_to_line_entry_not_the_payment_workspace(string action)
    {
        var number = "LINE-STAY-" + Guid.NewGuid().ToString("N")[..8];
        await Master("customers", number, "Line entry customer");
        await Master("items", number, "Line entry item");
        var path = await Create("/order-to-cash/orders/new", new() { ["Input.PartnerNumber"] = number, ["Input.Date"] = "2026-01-15" });
        await OrderAction(path, "AddLine", new() { ["Input.ItemNumber"] = number, ["Input.Quantity"] = "1", ["Input.Price"] = "5" });
        using var saved = await Post(path, new()
        {
            ["Input.CommandId"] = Guid.NewGuid().ToString(), ["Input.Action"] = action,
            ["Input.ItemNumber"] = number, ["Input.LineNumber"] = "1",
            ["Input.Quantity"] = "2", ["Input.Price"] = "5"
        });
        var redirect = await AssertRedirect(saved);
        Assert.That(redirect, Is.EqualTo(path + "#add-line-title"));
        var html = await Get(redirect);
        Assert.That(html, Does.Contain("id=\"add-line-title\""));
        if (action != "RemoveLine")
            Assert.That(html.IndexOf("id=\"order-delivery\"", StringComparison.Ordinal),
                Is.GreaterThan(html.IndexOf("id=\"add-line-title\"", StringComparison.Ordinal)));
    }

    [Test]
    public async Task Funded_draft_still_requires_acceptance_before_logistics()
    {
        var number = "FUNDED-" + Guid.NewGuid().ToString("N")[..8];
        await Master("customers", number, "Funded draft customer");
        await Master("items", number, "Funded draft item");
        var path = await Create("/order-to-cash/orders/new", new() { ["Input.PartnerNumber"] = number, ["Input.Date"] = "2026-01-15" });
        await OrderAction(path, "AddLine", new() { ["Input.ItemNumber"] = number, ["Input.Quantity"] = "1", ["Input.Price"] = "5" });
        var receipt = await Create("/order-to-cash/receipts/new", new()
        {
            ["Input.PartnerNumber"] = number, ["Input.Date"] = "2026-01-15", ["Input.Amount"] = "5", ["Input.Reference"] = "Fund draft"
        });
        await PostFund(receipt);
        await OrderAction(path, "AssignPayment", new() { ["Input.PaymentId"] = receipt.Split('/').Last(), ["Input.PaymentMethod"] = "Bank transfer" });
        var draft = await Get(path + "?operation=Ship");
        Assert.That(draft, Does.Contain("Fully funded").And.Not.Contain("id=\"logistics-title\"").And.Not.Contain("name=\"Input.WarehouseCode\""));
        await OrderAction(path, "Submit");
        var accepted = await Get(path + "?operation=Ship");
        Assert.That(accepted, Does.Contain("id=\"logistics-title\"").And.Contain("/warehouse/orders/" + path.Split('/').Last()));
        Assert.That(accepted.IndexOf("id=\"logistics-title\"", StringComparison.Ordinal), Is.GreaterThan(accepted.IndexOf("id=\"payment-terms-title\"", StringComparison.Ordinal)));
    }

    [Test]
    public async Task Credit_terms_release_logistics_without_prepayment_and_hold_preserves_shipment_history()
    {
        var number = "CREDIT-STAGE-" + Guid.NewGuid().ToString("N")[..8];
        var customer = await Master("customers", number, "Credit stages customer");
        await Master("items", number, "Credit stages item");
        using (var saved = await Post("/settings/payment-terms", new()
        {
            ["Input.Id"] = Guid.NewGuid().ToString(), ["Input.Code"] = number, ["Input.Description"] = "Net 12 days",
            ["Input.Kind"] = "NetDays", ["Input.Days"] = "12"
        })) await AssertRedirect(saved);
        var customerId = Regex.Match(customer, @"[0-9a-fA-F]{8}(?:-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}").Value;
        var settings = $"/master-data/customers/{customerId}/financial-settings";
        using (var saved = await Post(settings, new() { ["Input.TermCode"] = number, ["Input.CreditLimit"] = "100", ["Input.Version"] = Hidden(await Get(settings), "Input.Version") })) await AssertRedirect(saved);
        var path = await Create("/order-to-cash/orders/new", new() { ["Input.PartnerNumber"] = number, ["Input.Date"] = "2026-01-15" });
        await OrderAction(path, "AddLine", new() { ["Input.ItemNumber"] = number, ["Input.Quantity"] = "1", ["Input.Price"] = "5" });
        await OrderAction(path, "Submit");
        Assert.That(await Get(path + "?operation=Ship"), Does.Contain("Within credit limit").And.Contain("/warehouse/orders/" + path.Split('/').Last()));
        await Master("vendors", number, "Credit stages supplier");
        await Master("warehouses", number, "Credit stages warehouse");
        await Supplier(number, number, "1");
        var purchase = await Create("/procure-to-pay/orders/new", new() { ["Input.PartnerNumber"] = number, ["Input.Date"] = "2026-01-15" });
        await OrderAction(purchase, "AddLine", new() { ["Input.ItemNumber"] = number, ["Input.Quantity"] = "1", ["Input.Price"] = "1" });
        await OrderAction(purchase, "Submit");
        var payment = await Create("/procure-to-pay/payments/new", new()
        {
            ["Input.PartnerNumber"] = number, ["Input.Date"] = "2026-01-15", ["Input.Amount"] = "1", ["Input.Reference"] = "History test stock"
        });
        await PostFund(payment);
        await OrderAction(purchase, "AssignPayment", new() { ["Input.PaymentId"] = payment.Split('/').Last(), ["Input.PaymentMethod"] = "Bank transfer" });
        await OrderAction(purchase, "Receive", new() { ["Input.WarehouseCode"] = number, ["Input.Quantity"] = "1" });
        await OrderAction(path, "Ship", new() { ["Input.WarehouseCode"] = number, ["Input.Quantity"] = "0.5" });
        using (var saved = await Post(settings, new()
        {
            ["Input.TermCode"] = number, ["Input.CreditLimit"] = "0", ["Input.Version"] = Hidden(await Get(settings), "Input.Version")
        })) await AssertRedirect(saved);
        foreach (var action in new[] { "Ship", "Schedule" })
        {
            var held = await Get(path + "?operation=" + action);
            Assert.That(held, Does.Contain("Credit hold").And.Contain("Resolve the funding or credit hold")
                .And.Contain("id=\"logistics-title\"").And.Contain("Stock movement").And.Contain("Shipment ·")
                .And.Not.Contain("name=\"Input.WarehouseCode\"").And.Not.Contain("value=\"Schedule\"").And.Not.Contain("value=\"Ship\""));
        }
        using var blocked = await Post(path, new()
        {
            ["Input.Action"] = "Ship", ["Input.CommandId"] = Guid.NewGuid().ToString(),
            ["Input.LineNumber"] = "1", ["Input.WarehouseCode"] = "UNKNOWN", ["Input.Quantity"] = "1", ["Input.Date"] = "2026-01-15"
        });
        Assert.That(blocked.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(await AssertRedirect(blocked), Is.EqualTo("/warehouse/orders/" + path.Split('/').Last()), "Legacy inline shipping hands off without executing a stock command.");
    }
}
