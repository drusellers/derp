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
            var charges = sale + "/charges";
            var html = await Get(charges);
            using (var saved = await Post(charges + "?handler=Delivery", new()
            {
                ["DeliveryCommandId"] = Hidden(html, "DeliveryCommandId"), ["ShipToId"] = shipId.ToString(), ["ShippingAmount"] = "5",
            })) await AssertRedirect(saved);
            html = await Get(charges);
            using (var saved = await Post(charges + "?handler=Calculate", new() { ["TaxCommandId"] = Hidden(html, "TaxCommandId") })) await AssertRedirect(saved);
            Assert.That(await Get(charges), Does.Contain("Simulated"));
            var orderId = Guid.Parse(sale.Split('/').Last());
            var api = $"/api/sales/orders/{orderId}/tax";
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
            using (var response = await client.PutAsJsonAsync($"/api/customers/{customerId}/bill-tos/{billId}",
                new SaveCustomerAddress(billId, "HQ", new("Billing", "2 Main St", null, "Austin", "TX", "78701", "US"))))
                Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), await response.Content.ReadAsStringAsync());
            using (var response = await client.GetFromJsonAsync<JsonDocument>($"/api/customers/{customerId}/addresses"))
                Assert.That(response!.RootElement.GetProperty("data").GetProperty("billTos").GetArrayLength(), Is.EqualTo(1));
            client.DefaultRequestHeaders.Remove("X-CSRF-TOKEN");
            await OrderAction(sale, "Submit");
            var invoice = await OrderAction(sale, "PrepareInvoice");
            Assert.That(await Get(invoice), Does.Contain("49.50"));
            using (var posted = await Post(invoice, new() { ["commandId"] = Guid.NewGuid().ToString(), ["date"] = "2026-01-15" })) await AssertRedirect(posted);
        }
        finally { client = previousClient; }
    }
}
