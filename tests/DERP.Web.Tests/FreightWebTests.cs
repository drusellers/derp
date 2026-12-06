using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DERP.Customers;
using DERP.Warehouse;
using DERP.Migrations;
using Microsoft.EntityFrameworkCore;

namespace DERP.Web.Tests;

public sealed partial class WebWriteTests
{
    [Test]
    public async Task Freight_web_defaults_receipts_api_and_manual_delivery_use_the_same_boundary()
    {
        var customerPath = await Master("customers", "FREIGHT-C", "Freight customer");
        await Master("items", "FREIGHT-I", "Freight item");
        var customerId = Guid.Parse(global::System.Text.RegularExpressions.Regex.Match(customerPath, @"[0-9a-fA-F]{8}(?:-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}").Value);
        var shipId = Guid.NewGuid();
        await using (var customers = new CustomersDbContext(ModuleContexts.Options<CustomersDbContext>("customers", connectionString)))
        {
            customers.Add(new CustomerShipTo(shipId, customerId, "MAIN", new("Receiver", "1 Destination St", null, "Austin", "TX", "78701", "US")));
            await customers.SaveChangesAsync();
        }
        var locationPath = await Master("warehouses", "FREIGHT", "Origin");
        var locationId = Guid.Parse(global::System.Text.RegularExpressions.Regex.Match(locationPath, @"[0-9a-fA-F]{8}(?:-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}").Value);
        var locationHtml = await Get(locationPath);
        using (var save = await Post(locationPath, new()
        {
            ["Input.Version"] = Hidden(locationHtml, "Input.Version"), ["Input.Number"] = "FREIGHT",
            ["Input.Name"] = "Origin", ["Input.IsActive"] = "true", ["Input.HasAddress"] = "true",
            ["Input.AddressName"] = "Warehouse", ["Input.Line1"] = "100 Example Lane",
            ["Input.City"] = "Austin", ["Input.Region"] = "TX", ["Input.PostalCode"] = "78701", ["Input.CountryCode"] = "US"
        })) await AssertRedirect(save);
        var settingsHtml = await Get("/settings/freight/defaults");
        Assert.That(settingsHtml, Does.Contain("Demo Express").And.Contain("Demo Postal").And.Contain("First Class"));
        Assert.That(settingsHtml, Does.Contain("class=\"editor\""), "Use the shared grid spacing between fields and the save button.");
        using (var saved = await Post("/settings/freight/defaults", new()
        {
            ["ExpectedVersion"] = Hidden(settingsHtml, "ExpectedVersion"),
            ["OriginWarehouseId"] = locationId.ToString(), ["ServiceId"] = "three-day"
        })) await AssertRedirect(saved);
        var sale = await Create("/order-to-cash/orders/new", new() { ["Input.PartnerNumber"] = "FREIGHT-C", ["Input.Date"] = "2026-01-15" });
        await OrderAction(sale, "AddLine", new() { ["Input.ItemNumber"] = "FREIGHT-I", ["Input.Quantity"] = "2", ["Input.Price"] = "20" });
        var html = await Get(sale);
        Assert.That(html, Does.Contain("Ship Via").And.Not.Contain("name=\"Delivery.CarrierId\"").And.Not.Contain("name=\"Delivery.ShippingAmount\""));
        using (var saved = await Post(sale + "?handler=Delivery", new()
        {
            ["Delivery.DeliveryCommandId"] = Hidden(html, "Delivery.DeliveryCommandId"), ["Delivery.ShipToId"] = shipId.ToString(),
            ["Delivery.ShipViaId"] = "standard", ["Delivery.OriginWarehouseId"] = locationId.ToString(),
            ["Delivery.PlannedShipDate"] = "2026-10-23",
            ["Delivery.ShippingAmount"] = "0"
        })) await AssertRedirect(saved);
        html = await Get(sale + "/charges");
        Assert.That(html, Does.Contain("100 Example Lane").And.Contain("1 Destination St").And.Contain("2026-10-26").And.Contain("10.00 USD"));
        var orderId = Guid.Parse(sale.Split('/').Last());
        using (var offerings = await client.GetFromJsonAsync<JsonDocument>("/api/sales/freight/services"))
        {
            var rows = offerings!.RootElement.GetProperty("data");
            Assert.That(rows.GetArrayLength(), Is.EqualTo(4));
            var postal = rows.EnumerateArray().Single(r => r.GetProperty("id").GetString() == "first-class");
            Assert.That(postal.GetProperty("carrierId").GetString(), Is.EqualTo("demo-postal"));
            Assert.That(!postal.TryGetProperty("calendarDays", out var days) || days.ValueKind == JsonValueKind.Null, Is.True);
        }
        using (var denied = await client.PostAsJsonAsync($"/api/oms/sales/orders/{orderId}/freight/quote", new { commandId = Guid.NewGuid() }))
            Assert.That(denied.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        using (var token = await client.GetFromJsonAsync<JsonDocument>("/api/antiforgery"))
            client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", token!.RootElement.GetProperty("data").GetProperty("requestToken").GetString());
        try
        {
            var commandId = Guid.NewGuid();
            var request = new { commandId, originWarehouseId = locationId, shipToId = shipId, carrierId = "demo-express", serviceId = "one-day", plannedShipDate = "2026-10-23" };
            for (var i = 0; i < 2; i++)
            {
                using var result = await client.PostAsJsonAsync($"/api/oms/sales/orders/{orderId}/freight/quote", request);
                Assert.That(result.StatusCode, Is.EqualTo(HttpStatusCode.OK), await result.Content.ReadAsStringAsync());
            }
            using (var wrongCarrier = await client.PostAsJsonAsync($"/api/oms/sales/orders/{orderId}/freight/quote",
                new { commandId = Guid.NewGuid(), originWarehouseId = locationId, shipToId = shipId, carrierId = "demo-postal", serviceId = "one-day", plannedShipDate = "2026-10-23" }))
                Assert.That(wrongCarrier.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            using var forged = await client.PostAsJsonAsync($"/api/oms/sales/orders/{orderId}/freight/quote",
                new { commandId = Guid.NewGuid(), originWarehouseId = locationId, shipToId = shipId, serviceId = "one-day", plannedShipDate = "2026-10-23", shippingAmount = 0 });
            Assert.That(forged.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            using (var via = await client.PostAsJsonAsync($"/api/oms/sales/orders/{orderId}/freight/quote",
                new { commandId = Guid.NewGuid(), originWarehouseId = locationId, shipToId = shipId, shipViaId = "two-day", plannedShipDate = "2026-10-23" }))
                Assert.That(via.StatusCode, Is.EqualTo(HttpStatusCode.OK), await via.Content.ReadAsStringAsync());
            using var history = await client.GetFromJsonAsync<JsonDocument>($"/api/oms/sales/orders/{orderId}/freight");
            Assert.That(history!.RootElement.GetProperty("data").GetProperty("calculations").GetArrayLength(), Is.EqualTo(3));
        }
        finally { client.DefaultRequestHeaders.Remove("X-CSRF-TOKEN"); }
        html = await Get(sale + "/charges");
        using (var rejected = await Post(sale + "/charges?handler=Delivery", new()
        {
            ["DeliveryCommandId"] = Hidden(html, "DeliveryCommandId"), ["ShipToId"] = shipId.ToString(),
            ["FreightMode"] = "manual", ["ShippingAmount"] = "0"
        })) Assert.That(await rejected.Content.ReadAsStringAsync(), Does.Contain("External freight amounts use the delivery API"));
        using (var token = await client.GetFromJsonAsync<JsonDocument>("/api/antiforgery"))
            client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", token!.RootElement.GetProperty("data").GetProperty("requestToken").GetString());
        try
        {
            using var external = await client.PostAsJsonAsync($"/api/oms/sales/orders/{orderId}/delivery",
                new { commandId = Guid.NewGuid(), shipToId = shipId, shippingAmount = 0 });
            Assert.That(external.StatusCode, Is.EqualTo(HttpStatusCode.OK), await external.Content.ReadAsStringAsync());
        }
        finally { client.DefaultRequestHeaders.Remove("X-CSRF-TOKEN"); }
        var after = await Get(sale + "/charges");
        Assert.That(after, Does.Contain("Historical").And.Contain("100 Example Lane"));
    }
}
