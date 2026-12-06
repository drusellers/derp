using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using DERP.Customers;
using DERP.GL;
using DERP.Migrations;
using Microsoft.AspNetCore.Mvc.Testing;

namespace DERP.Web.Tests;

public sealed partial class WebWriteTests
{
    [Test]
    public async Task Sales_tax_addresses_shipping_and_invoice_posting_work_through_UI_and_API()
    {
        await using (var gl = new GlDbContext(ModuleContexts.Options<GlDbContext>("gl", connectionString)))
        { gl.AddRange(new Account("2210", "Tax payable", AccountType.Liability), new Account("4110", "Freight revenue", AccountType.Revenue)); await gl.SaveChangesAsync(); }
        await using var taxFactory = new DerpWebApiTests.DerpWebApplicationFactory(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Derp"] = connectionString, ["Sales:Accounts:Receivables"] = "1100", ["Sales:Accounts:Revenue"] = "4000", ["Sales:Accounts:Cash"] = "1000",
            ["Sales:Accounts:TaxPayable"] = "2210", ["Sales:Accounts:ShippingRevenue"] = "4110",
            ["Tax:Stub:Rates"] = "[{\"jurisdiction\":\"Test\",\"taxType\":\"sales\",\"rate\":0.1}]",
            ["Processes:Enabled"] = "true",
        });
        var previousClient = client;
        using var taxClient = taxFactory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client = taxClient;
        try
        {
            var customerPath = await Master("customers", "TAX-C", "Tax customer");
            await Master("items", "TAX-I", "Tax item");
            var customerId = Guid.Parse(Regex.Match(customerPath, @"[0-9a-fA-F]{8}(?:-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}").Value);
            var addressPage = $"/master-data/customers/{customerId}/addresses";
            var addressHtml = await Get(addressPage);
            var shipId = Guid.Parse(Hidden(addressHtml, "Input.Id"));
            using (var saved = await Post(addressPage, new()
            {
                ["Input.Id"] = shipId.ToString(), ["Input.ShipTo"] = "true", ["Input.IsActive"] = "true", ["Input.Code"] = "MAIN", ["Input.Name"] = "Receiver",
                ["Input.Line1"] = "1 Main St", ["Input.City"] = "Austin", ["Input.Region"] = "TX", ["Input.PostalCode"] = "78701", ["Input.CountryCode"] = "US",
            })) await AssertRedirect(saved);
            var sale = await Create("/order-to-cash/orders/new", new() { ["Input.PartnerNumber"] = "TAX-C", ["Input.Date"] = "2026-01-15" });
            await OrderAction(sale, "AddLine", new() { ["Input.ItemNumber"] = "TAX-I", ["Input.Quantity"] = "2", ["Input.Price"] = "20" });
            var originId = await DemoFreightOrigin("TAX-ORIGIN");
            var charges = sale + "/charges";
            var html = await Get(charges);
            Assert.That(html, Does.Contain("Freight charge").And.Contain("Save delivery and freight").And.Not.Contain("Shipping charge")
                .And.Not.Contain("id=\"tax-action-title\""));
            using (var saved = await Post(charges + "?handler=Delivery", new()
            {
                ["DeliveryCommandId"] = Hidden(html, "DeliveryCommandId"), ["ShipToId"] = shipId.ToString(),
                ["CarrierId"] = "demo-postal", ["ServiceId"] = "first-class", ["OriginWarehouseId"] = originId, ["PlannedShipDate"] = "2026-01-15",
            })) await AssertRedirect(saved);
            await AssertLearningHint(sale, "Review delivery and calculate required tax");
            html = await Get(charges);
            using (var saved = await Post(charges + "?handler=Calculate", new() { ["TaxCommandId"] = Hidden(html, "TaxCommandId") })) await AssertRedirect(saved);
            Assert.That(await Get(charges), Does.Contain("Simulated"));
            await AssertLearningHint(sale, "Review the draft, then submit", "Submit");
            var orderId = Guid.Parse(sale.Split('/').Last());
            var api = $"/api/oms/sales/orders/{orderId}/tax";
            using (var denied = await client.PostAsJsonAsync(api + "/calculate", new { commandId = Guid.NewGuid() })) Assert.That(denied.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            using (var token = await client.GetFromJsonAsync<JsonDocument>("/api/antiforgery"))
                client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", token!.RootElement.GetProperty("data").GetProperty("requestToken").GetString());
            var command = Guid.NewGuid();
            for (var i = 0; i < 2; i++)
            {
                using var response = await client.PostAsJsonAsync(api + "/calculate", new { commandId = command });
                Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), await response.Content.ReadAsStringAsync());
            }
            using (var detail = await client.GetFromJsonAsync<JsonDocument>(api))
            {
                var data = detail!.RootElement.GetProperty("data");
                Assert.That(data.GetProperty("order").GetProperty("total").GetDecimal(), Is.EqualTo(49.5m));
                Assert.That(data.GetProperty("calculations").GetArrayLength(), Is.EqualTo(2));
            }
            var billId = Guid.NewGuid();
            using (var response = await client.PutAsJsonAsync($"/api/mdm/customers/{customerId}/bill-tos/{billId}",
                new SaveCustomerAddress(billId, "HQ", new("Billing", "2 Main St", null, "Austin", "TX", "78701", "US"))))
                Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), await response.Content.ReadAsStringAsync());
            using (var response = await client.GetFromJsonAsync<JsonDocument>($"/api/mdm/customers/{customerId}/addresses"))
                Assert.That(response!.RootElement.GetProperty("data").GetProperty("billTos").GetArrayLength(), Is.EqualTo(1));
            client.DefaultRequestHeaders.Remove("X-CSRF-TOKEN");
            html = await Get(charges);
            using (var saved = await Post(charges + "?handler=Delivery", new()
            {
                ["DeliveryCommandId"] = Hidden(html, "DeliveryCommandId"), ["ShipToId"] = shipId.ToString(),
                ["BillToId"] = billId.ToString(), ["CarrierId"] = "demo-postal", ["ServiceId"] = "first-class",
                ["OriginWarehouseId"] = originId, ["PlannedShipDate"] = "2026-01-15",
            })) await AssertRedirect(saved);
            html = await Get(charges);
            using (var saved = await Post(charges + "?handler=Calculate", new() { ["TaxCommandId"] = Hidden(html, "TaxCommandId") })) await AssertRedirect(saved);
            var orderHtml = await Get(sale);
            foreach (var (addressId, shipTo, code) in new[] { (shipId, "True", "MAIN"), (billId, "False", "HQ") })
            {
                var link = Regex.Matches(orderHtml, "<a href=\"([^\"]+)\">([^<]+)</a>").Cast<Match>()
                    .Single(m => m.Groups[2].Value == code);
                var href = WebUtility.HtmlDecode(link.Groups[1].Value);
                Assert.That(href, Does.StartWith(addressPage).And.Contain($"addressId={addressId}").And.Contain($"shipTo={shipTo}"));
                var addressDetail = await Get(href);
                Assert.That(Hidden(addressDetail, "Input.Code"), Is.EqualTo(code));
                Assert.That(Hidden(addressDetail, "Input.Id"), Is.EqualTo(addressId.ToString()));
            }
            var totals = Regex.Match(orderHtml, "<dl[^>]*aria-label=\"Order totals\"[\\s\\S]*?</dl>").Value;
            foreach (var (label, value) in new[] { ("Subtotal", "40.00"), ("Freight", "5.00"), ("Tax", "4.50"), ("Total", "49.50") })
                Assert.That(totals, Does.Match($"<dt>{label}</dt>\\s*<dd>\\s*{Regex.Escape(value)}\\s*</dd>"));
            Assert.That(orderHtml.IndexOf("aria-label=\"Order totals\"", StringComparison.Ordinal),
                Is.GreaterThan(orderHtml.IndexOf("</table>", StringComparison.Ordinal)));
            await OrderAction(sale, "Submit");
            var invoice = await OrderAction(sale, "PrepareInvoice");
            var invoiceHtml = await Get(invoice);
            Assert.That(invoiceHtml, Does.Contain("49.50"));
            Assert.That(invoiceHtml, Does.Contain($"href=\"{CustomerTabPath(customerPath)}\""));
            Assert.That(invoiceHtml, Does.Contain("Line 1"));
            Assert.That(invoiceHtml, Does.Contain("Shipping"));
            Assert.That(invoiceHtml, Does.Not.Contain("Source component "));
            var taxLinks = Regex.Matches(invoiceHtml, "href=\"([^\"]+/charges#tax-([0-9a-f-]+))\"");
            Assert.That(taxLinks.Count, Is.EqualTo(2), "Line and shipping allocations link to their retained source components.");
            var chargesHtml = await Get(charges);
            Assert.That(chargesHtml, Does.Contain("Delivery, freight and tax are read-only because this order is accepted.")
                .And.Contain("<dt>Freight charge</dt>").And.Contain("Tax calculation history")
                .And.Not.Contain("Save delivery and freight"));
            foreach (var code in new[] { "MAIN", "HQ" })
                Assert.That(chargesHtml, Does.Match("href=\"/master-data/customers/[^\"]+/addresses\\?[^\"]+\">" + code + "</a>"));
            var businessContent = Regex.Replace(chargesHtml, "<details\\b[^>]*>[\\s\\S]*?</details>", "");
            businessContent = Regex.Replace(businessContent, "<[^>]+>", "");
            Assert.That(businessContent, Does.Not.Match("[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}"));
            foreach (Match link in taxLinks)
            {
                Assert.That(link.Groups[1].Value, Does.StartWith(charges + "#tax-"));
                Assert.That(chargesHtml, Does.Contain($"id=\"tax-{link.Groups[2].Value}\""));
            }
            Assert.That(chargesHtml, Does.Contain("Line 1</a>"));
            Assert.That(chargesHtml, Does.Contain("href=\"#calculation-"));
            using (var posted = await Post(invoice, new() { ["commandId"] = Guid.NewGuid().ToString(), ["date"] = "2026-01-15" })) await AssertRedirect(posted);
            Assert.That(Regex.Matches(await Get(invoice), "href=\"[^\"]+/charges#tax-[0-9a-f-]+\"").Count, Is.EqualTo(2));
        }
        finally { client = previousClient; }
    }
}
