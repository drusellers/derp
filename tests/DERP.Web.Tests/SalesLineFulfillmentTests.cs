using System.Text.RegularExpressions;

namespace DERP.Web.Tests;

public sealed partial class WebWriteTests
{
    [Test]
    public async Task Sales_lines_show_unshipped_partial_and_full_fulfillment()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var customer = "SHIP-C-" + suffix;
        var vendor = "SHIP-V-" + suffix;
        var item = "SHIP-I-" + suffix;
        var warehouse = "SHIP-L-" + suffix;
        await Master("customers", customer, "Shipping customer");
        await Master("vendors", vendor, "Shipping vendor");
        var itemOverview = await Master("items", item, "Shipping item");
        await Master("warehouses", warehouse, "Shipping warehouse");
        await Supplier(vendor, item, "10");
        var purchase = await Create("/procure-to-pay/orders/new", new()
        {
            ["Input.PartnerNumber"] = vendor, ["Input.Date"] = "2026-01-15",
        });
        await OrderAction(purchase, "AddLine", new() { ["Input.ItemNumber"] = item, ["Input.Quantity"] = "2", ["Input.Price"] = "10" });
        await OrderAction(purchase, "Submit");
        var payment = await Create("/procure-to-pay/payments/new", new()
        {
            ["Input.PartnerNumber"] = vendor, ["Input.Date"] = "2026-01-15", ["Input.Amount"] = "20", ["Input.Reference"] = "Shipping test payment",
        });
        await PostFund(payment);
        await OrderAction(purchase, "AssignPayment", new() { ["Input.PaymentId"] = payment.Split('/').Last(), ["Input.PaymentMethod"] = "CreditCard" });
        await OrderAction(purchase, "Receive", new() { ["Input.WarehouseCode"] = warehouse, ["Input.Quantity"] = "2" });

        var sale = await Create("/order-to-cash/orders/new", new()
        {
            ["Input.PartnerNumber"] = customer, ["Input.Date"] = "2026-01-15",
        });
        await OrderAction(sale, "AddLine", new() { ["Input.ItemNumber"] = item, ["Input.Quantity"] = "2", ["Input.Price"] = "20" });
        async Task AssertLine(string shipped, string remaining, string status)
        {
            var table = Regex.Match(await Get(sale), "<caption>Agreed order lines</caption>[\\s\\S]*?</table>").Value;
            Assert.That(table, Does.Contain("<th class=\"number\">Shipped</th>")
                .And.Contain("<th class=\"number\">Remaining</th>").And.Contain("<th>Fulfillment</th>"));
            Assert.That(table, Does.Contain($"<td class=\"number\">{shipped}</td><td class=\"number\">{remaining}</td><td>{status}</td>"));
        }
        Assert.That(Regex.Match(await Get(sale), "<caption>Agreed order lines</caption>[\\s\\S]*?</table>").Value,
            Does.Not.Contain("<th>Fulfillment</th>").And.Not.Contain(">Shipped</th>"));
        var overview = await Get(itemOverview + "/inventory");
        Assert.That(overview, Does.Contain("Inventory levels").And.Contain("Shipping warehouse")
            .And.Contain("Shipping vendor").And.Contain("DEMO-" + item)
            .And.Contain("No open demand for this item.").And.Contain(itemOverview + "/edit"));
        Assert.That(overview, Does.Not.Contain("name=\"Input.Name\""));
        Assert.That(await Get(itemOverview + "/edit"), Does.Contain("name=\"Input.Name\""));
        var draftHtml = await Get(sale);
        var addLinePosition = draftHtml.IndexOf("id=\"add-line-title\"", StringComparison.Ordinal);
        var paymentPosition = draftHtml.IndexOf("id=\"payment-terms-title\"", StringComparison.Ordinal);
        var logisticsPosition = draftHtml.IndexOf("id=\"logistics-title\"", StringComparison.Ordinal);
        Assert.That(addLinePosition, Is.GreaterThanOrEqualTo(0));
        Assert.That(paymentPosition, Is.GreaterThan(addLinePosition));
        Assert.That(logisticsPosition, Is.EqualTo(-1));
        Assert.That(draftHtml, Does.Contain("Prepayment required").And.Contain("Customer financial settings"));
        Assert.That(Hidden(draftHtml, "Finance.Action"), Is.EqualTo("RecordCash"));
        Assert.That(await Get(sale + "?operation=Ship"), Does.Not.Contain("name=\"Input.FreightProvider\""));
        await OrderAction(sale, "Submit");
        overview = await Get(itemOverview + "/inventory");
        Assert.That(overview, Does.Contain("2 EA remaining across 1 sales order lines.")
            .And.Contain("Schedule needed").And.Contain(sale));
        await OrderAction(sale, "Schedule", new() { ["Input.WarehouseCode"] = warehouse });
        var receipt = await Create("/order-to-cash/receipts/new", new()
        {
            ["Input.PartnerNumber"] = customer, ["Input.Date"] = "2026-01-15", ["Input.Amount"] = "40", ["Input.Reference"] = "Shipping test receipt",
        });
        await PostFund(receipt);
        await OrderAction(sale, "AssignPayment", new() { ["Input.PaymentId"] = receipt.Split('/').Last(), ["Input.PaymentMethod"] = "CreditCard" });
        Assert.That(await Get(sale + "?operation=Ship"), Does.Contain("/warehouse/orders/" + sale.Split('/').Last()).And.Not.Contain("name=\"Input.FreightProvider\""));
        var scheduleHtml = await Get(sale + "?operation=Schedule");
        var stockJson = Regex.Match(scheduleHtml, """<script type="application/json" data-line-stock>([\s\S]*?)</script>""").Groups[1].Value;
        using (var stockData = System.Text.Json.JsonDocument.Parse(stockJson))
        {
            var stockWarehouse = stockData.RootElement.GetProperty("1").EnumerateArray()
                .Single(row => row.GetProperty("Code").GetString() == warehouse);
            Assert.That(stockWarehouse.GetProperty("OnHand").GetDecimal(), Is.EqualTo(2));
            Assert.That(stockWarehouse.GetProperty("Unit").GetString(), Is.EqualTo("EA"));
        }
        Assert.That(scheduleHtml, Does.Contain("role=\"combobox\"").And.Contain("stock-warehouse.js"));
        var (shippingPage, shippingFields) = await WarehouseForm(sale, "Ship", new() { ["Input.WarehouseCode"] = warehouse, ["Input.Quantity"] = "1" });
        var shipmentForm = await Get(shippingPage);
        var carrierPicker = Regex.Match(shipmentForm, """<select[^>]*name="Input.CarrierId"[^>]*>[\s\S]*?</select>""").Value;
        Assert.That(carrierPicker, Does.Contain("value=\"demo-express\"").And.Contain("Demo Express")
            .And.Contain("value=\"demo-postal\"").And.Contain("Not recorded"));
        Assert.That(shipmentForm, Does.Not.Contain("placeholder=\"e.g. FedEx\""));
        Assert.That(shipmentForm, Does.Contain("min=\"2026-01-15\"")
            .And.Contain("id=\"shipment-date-help\"").And.Contain("actual date the goods ship"));
        Assert.That(shipmentForm, Does.Contain("Manual bin selection").And.Contain("DEFAULT").And.Contain(sale));
        var earlyFields = new Dictionary<string, string>(shippingFields) { ["Input.Date"] = "2026-01-14" };
        using (var blocked = await Post(shippingPage, earlyFields))
        {
            var feedback = await blocked.Content.ReadAsStringAsync();
            Assert.That(feedback, Does.Contain("Shipment date 2026-01-14 is before order date 2026-01-15.")
                .And.Contain("data-failure-code=\"AllocateAndShip.date\"")
                .And.Contain("value=\"2026-01-14\"").And.Contain(warehouse)
                .And.Not.Contain("ShipOrder blocked:"));
        }
        await AssertLine("0", "2", "Not shipped");
        var partialShipment = await OrderAction(sale, "Ship", new() { ["Input.WarehouseCode"] = warehouse, ["Input.Quantity"] = "1" });
        Assert.That(partialShipment, Is.EqualTo(shippingPage));
        await AssertLine("1", "1", "Partially shipped");
        overview = await Get(itemOverview + "/inventory");
        Assert.That(overview, Does.Contain("1 EA remaining across 1 sales order lines.")
            .And.Contain("Shipping warehouse"));
        Assert.That(Regex.Match(overview, "<caption>On-hand inventory by warehouse</caption>[\\s\\S]*?</table>").Value,
            Does.Contain("<td class=\"number\">1</td>"));
        var invalidFields = new Dictionary<string, string>(shippingFields)
            { ["Input.CommandId"] = Guid.NewGuid().ToString(), ["Input.CarrierId"] = "FedEx" };
        using (var invalidCarrier = await Post(shippingPage, invalidFields))
            Assert.That(await invalidCarrier.Content.ReadAsStringAsync(), Does.Contain("Choose an active freight carrier"));
        await AssertLine("1", "1", "Partially shipped");
        var completedShipment = await OrderAction(sale, "Ship", new() { ["Input.WarehouseCode"] = warehouse, ["Input.Quantity"] = "1", ["Input.FreightProvider"] = "demo-express" });
        Assert.That(completedShipment, Is.EqualTo(shippingPage));
        await AssertLine("2", "0", "Fully shipped");
        Assert.That(await Get(itemOverview + "/inventory"), Does.Contain("No open demand for this item."));
        var shippedHtml = await Get(sale);
        var logisticsStart = shippedHtml.IndexOf("<h2 id=\"logistics-title\">Logistics</h2>", StringComparison.Ordinal);
        Assert.That(logisticsStart, Is.GreaterThan(shippedHtml.IndexOf("<caption>Agreed order lines", StringComparison.Ordinal))
            .And.GreaterThan(shippedHtml.IndexOf("class=\"order-payments\"", StringComparison.Ordinal)));
        var billingStart = shippedHtml.IndexOf("id=\"billing-handoff\"", StringComparison.Ordinal);
        Assert.That(billingStart, Is.GreaterThan(logisticsStart));
        Assert.That(shippedHtml, Does.Contain("Now put on your Accounts receivable hat")
            .And.Contain("Warehouse &#x2192; Accounts receivable"));
        Assert.That(shippedHtml.IndexOf("id=\"order-operation-title\"", StringComparison.Ordinal), Is.GreaterThan(billingStart));
        Assert.That(shippedHtml.IndexOf("id=\"order-workspace\"", StringComparison.Ordinal), Is.GreaterThan(billingStart));
        Assert.That(Regex.Matches(shippedHtml, "id=\"order-workspace\"").Count, Is.EqualTo(1));
        var logistics = shippedHtml[logisticsStart..];
        logistics = logistics[..logistics.IndexOf("</section>", StringComparison.Ordinal)];
        Assert.That(logistics, Does.Match("href=\"/warehouse/warehouses/[^\"]+\"[^>]*>" + warehouse)
            .And.Match("href=\"/master-data/items/[^\"]+\"[^>]*>" + item));
        Assert.That(Regex.Replace(logistics, "<[^>]+>", ""), Does.Not.Match("[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}"));
        Assert.That(logistics, Does.Contain("Freight provider: Demo Express").And.Contain("Freight provider: Not recorded"));
        var movementLink = Regex.Match(logistics, "href=\"(/stock/movements/[^\"]+)\"").Groups[1].Value;
        Assert.That(movementLink, Is.Not.Empty);
        Assert.That(await Get(movementLink), Does.Contain("Recorded evidence").And.Contain("Shipping item").And.Contain("Shipping warehouse"));
        var itemLink = Regex.Match(shippedHtml, "href=\"(/master-data/items/[^\"]+)\"").Groups[1].Value;
        Assert.That(await Get(itemLink), Does.Contain("Shipping item"));
        var locationLink = Regex.Match(logistics, "href=\"(/warehouse/warehouses/[^\"]+)\"").Groups[1].Value;
        Assert.That(await Get(locationLink), Does.Contain("Shipping warehouse"));
        var invoice = await OrderAction(sale, "PrepareInvoice");
        await InvoiceAction(invoice, "Post");
        await OrderAction(sale, "Close");
        foreach (var path in new[] { sale, sale + "?operation=Submit" })
        {
            var html = await Get(path);
            Assert.That(html, Does.Contain("Order processing is complete").And.Contain("Related invoices")
                .And.Contain("Recorded history").And.Not.Contain("id=\"order-operation-title\"")
                .And.Not.Contain("name=\"Input.Action\""));
        }
    }

    [Test]
    public async Task Cancelled_sales_order_shows_history_instead_of_submit_form()
    {
        var customer = "CANCEL-C-" + Guid.NewGuid().ToString("N")[..8];
        await Master("customers", customer, "Cancelled order customer");
        var sale = await Create("/order-to-cash/orders/new", new()
        {
            ["Input.PartnerNumber"] = customer, ["Input.Date"] = "2026-01-15",
        });
        await OrderAction(sale, "Cancel", new() { ["Input.Reason"] = "No longer needed" });
        var html = await Get(sale + "?operation=Submit");
        Assert.That(html, Does.Contain("This order is cancelled").And.Contain("Recorded history")
            .And.Not.Contain("id=\"order-operation-title\"").And.Not.Contain("name=\"Input.Action\""));
    }
}
