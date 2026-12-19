using System.Net;
using System.Text.RegularExpressions;
using DERP.Customers;
using DERP.Migrations;
using DERP.Sales;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DERP.Web.Tests;

public sealed partial class WebWriteTests
{
    private sealed class RestrictedSalesOrderWrites : DERP.Abstractions.IOperationAuthorizer
    {
        public Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken ct = default) =>
            Task.FromResult(operation is not ("QuoteOrderFreight" or "CalculateOrderTax" or "AddOrderLine"));
    }

    [Test]
    public async Task Conventional_sales_order_edits_delivery_and_tax_without_the_guided_workspace()
    {
        var customerPath = await Master("customers", "NORMAL-C", "Normal order customer");
        var customerId = Guid.Parse(Regex.Match(customerPath, @"[0-9a-fA-F]{8}(?:-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}").Value);
        await Master("items", "NORMAL-I", "Normal order item");
        var shipId = Guid.NewGuid();
        var billId = Guid.NewGuid();
        await using (var customers = new CustomersDbContext(ModuleContexts.Options<CustomersDbContext>("customers", connectionString)))
        {
            customers.Add(new CustomerShipTo(shipId, customerId, "DESTINATION", new("Receiver", "1 Main St", null, "Austin", "TX", "78701", "US")));
            customers.Add(new CustomerBillTo(billId, customerId, "BILLING", new("Billing", "2 Main St", null, "Austin", "TX", "78701", "US")));
            await customers.SaveChangesAsync();
        }
        var origin = await DemoFreightOrigin("NORMAL-ORIGIN");
        var document = await Create("/sales/orders/new", new() { ["Input.PartnerNumber"] = "NORMAL-C", ["Input.Date"] = "2026-01-15" });
        Assert.That(await Get(document), Does.Contain("Add an order line"));
        var editor = await Get(document + "/edit");
        Assert.That(editor, Does.Contain(document + "#order-delivery"));
        using (var saved = await Post(document + "/edit", new()
        {
            ["Input.CommandId"] = Hidden(editor, "Input.CommandId"), ["Input.ExpectedVersion"] = Hidden(editor, "Input.ExpectedVersion"),
            ["Input.Date"] = "2026-01-15", ["Input.Lines[0].ItemNumber"] = "NORMAL-I", ["Input.Lines[0].Quantity"] = "2"
        })) await AssertRedirect(saved);
        var html = await Get(document);
        var deliveryForm = Regex.Match(html, """<form[^>]*action="[^"]+handler=Delivery"[\s\S]*?</form>""").Value;
        Assert.That(deliveryForm, Does.Contain(document).And.Not.Contain("/order-to-cash/")
            .And.Contain("Delivery.ShipToId").And.Contain("Delivery.BillToId").And.Contain("DESTINATION").And.Contain("BILLING"));
        var fields = new Dictionary<string, string>
        {
            ["Delivery.DeliveryCommandId"] = Hidden(html, "Delivery.DeliveryCommandId"),
            ["Delivery.ShipToId"] = shipId.ToString(), ["Delivery.BillToId"] = billId.ToString(),
            ["Delivery.OriginWarehouseId"] = origin, ["Delivery.ShipViaId"] = "standard", ["Delivery.PlannedShipDate"] = "2026-10-23"
        };
        using (var denied = await client.PostAsync(document + "?handler=Delivery", new FormUrlEncodedContent(fields)))
            Assert.That(denied.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        await using (var restrictedHost = factory.WithWebHostBuilder(b => b.ConfigureServices(s =>
        {
            s.RemoveAll<DERP.Abstractions.IOperationAuthorizer>();
            s.AddSingleton<DERP.Abstractions.IOperationAuthorizer, RestrictedSalesOrderWrites>();
        })))
        {
            var previous = client;
            using var restrictedClient = restrictedHost.CreateClient();
            client = restrictedClient;
            try
            {
                Assert.That(await Get(document), Does.Not.Contain("Save delivery and freight").And.Not.Contain("handler=AddLine"));
                using var denied = await Post(document + "?handler=Delivery", fields);
                Assert.That(denied.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
                using var deniedLine = await Post(document + "?handler=AddLine", new()
                {
                    ["Line.CommandId"] = Guid.NewGuid().ToString(), ["Line.Quantity"] = "1"
                });
                Assert.That(deniedLine.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
            }
            finally { client = previous; }
        }
        fields["Delivery.PlannedShipDate"] = "not-a-date";
        using (var invalid = await Post(document + "?handler=Delivery", fields))
        {
            html = await invalid.Content.ReadAsStringAsync();
            Assert.That(html, Does.Contain("not-a-date").And.Contain($"value=\"{shipId}\" selected=\"selected\""));
        }
        fields["Delivery.PlannedShipDate"] = "2026-10-23";
        fields["Delivery.ShipToId"] = Guid.NewGuid().ToString();
        using (var invalid = await Post(document + "?handler=Delivery", fields))
        {
            Assert.That(invalid.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(await invalid.Content.ReadAsStringAsync(), Does.Contain("This action is blocked."));
        }
        fields["Delivery.ShipToId"] = shipId.ToString();
        for (var i = 0; i < 2; i++)
        {
            using var saved = await Post(document + "?handler=Delivery", fields);
            Assert.That(await AssertRedirect(saved), Is.EqualTo(document + "#order-delivery"));
        }
        html = await Get(document);
        Assert.That(WebUtility.HtmlDecode(html), Does.Match("""(?s)<dl class="status-bar sales-order-facts"[^>]*>.*?<dt>Ship to</dt><dd>DESTINATION · Austin</dd>.*?<dt>Bill to</dt><dd>BILLING · Austin</dd>.*?</dl>\s*<div id="order-lines">"""));
        using (var calculated = await Post(document + "?handler=Calculate", new()
        {
            ["Delivery.TaxCommandId"] = Hidden(html, "Delivery.TaxCommandId")
        })) Assert.That(await AssertRedirect(calculated), Is.EqualTo(document + "#order-delivery"));
        await using var sales = new SalesDbContext(ModuleContexts.Options<SalesDbContext>("sales", connectionString));
        var orderId = Guid.Parse(document.Split('/').Last());
        var order = await sales.SalesOrders.AsNoTracking().SingleAsync(o => o.Id == orderId);
        Assert.That(order.ShipToId, Is.EqualTo(shipId));
        Assert.That(order.BillToId, Is.EqualTo(billId));
        Assert.That(order.CurrentTaxCalculationId, Is.Not.Null);
        html = await Get(document);
        using (var submitted = await Post(document, new()
        {
            ["Input.CommandId"] = Guid.NewGuid().ToString(), ["Input.ExpectedVersion"] = Hidden(html, "Input.ExpectedVersion"), ["Input.Action"] = "Submit"
        })) await AssertRedirect(submitted);
        html = await Get(document);
        Assert.That(html, Does.Contain("read-only because this order is pendingapproval")
            .And.Not.Contain("Save delivery and freight").And.Not.Contain("name=\"Delivery.TaxCommandId\"")
            .And.Not.Contain("handler=AddLine"));
        fields["Delivery.DeliveryCommandId"] = Guid.NewGuid().ToString();
        using (var blocked = await Post(document + "?handler=Delivery", fields))
        {
            Assert.That(blocked.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(await blocked.Content.ReadAsStringAsync(), Does.Contain("This action is blocked."));
        }
        Assert.That((await sales.SalesOrders.AsNoTracking().SingleAsync(o => o.Id == orderId)).Status, Is.EqualTo(OrderStatus.PendingApproval));
    }
}
