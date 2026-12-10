using System.Net;
using DERP.Abstractions;
using DERP.Migrations;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DERP.Web.Tests;

public sealed partial class WebWriteTests
{
    [TestCase(false, false)]
    [TestCase(false, true)]
    [TestCase(true, false)]
    [TestCase(true, true)]
    public async Task Cash_related_records_have_independent_authorized_links_on_GET_and_invalid_POST(bool vendor, bool guided)
    {
        var number = "NAV-" + Guid.NewGuid().ToString("N")[..8];
        var name = "Private navigation counterparty";
        await Master(vendor ? "vendors" : "customers", number, name);
        var area = vendor ? "procure-to-pay" : "order-to-cash";
        var order = await Create($"/{area}/orders/new", new()
        { ["Input.PartnerNumber"] = number, ["Input.Date"] = "2026-01-15" });
        var orderId = Guid.Parse(order.Split('/').Last());
        var cash = await Create($"/{area}/{(vendor ? "payments" : "receipts")}/new", new()
        {
            ["Input.PartnerNumber"] = number, ["Input.Date"] = "2026-01-15",
            ["Input.Amount"] = "10", ["Input.Reference"] = "Navigation test", ["SourceOrderId"] = orderId.ToString()
        });
        string orderNumber;
        Guid partyId;
        if (vendor)
        {
            await using var db = new DERP.Purchasing.PurchasingDbContext(ModuleContexts.Options<DERP.Purchasing.PurchasingDbContext>("purchasing", connectionString));
            var row = await db.PurchaseOrders.SingleAsync(o => o.Id == orderId);
            orderNumber = row.Number; partyId = row.VendorId;
        }
        else
        {
            await using var db = new DERP.Sales.SalesDbContext(ModuleContexts.Options<DERP.Sales.SalesDbContext>("sales", connectionString));
            var row = await db.SalesOrders.SingleAsync(o => o.Id == orderId);
            orderNumber = row.Number; partyId = row.CustomerId;
        }
        await using var configured = factory.WithWebHostBuilder(builder => builder.ConfigureAppConfiguration((_, config) =>
            config.AddInMemoryCollection(new Dictionary<string, string?> { ["Processes:Enabled"] = guided.ToString() })));
        using var browser = configured.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var html = await browser.GetStringAsync(cash);
        Assert.That(html, Does.Contain($"href=\"{order}\"").And.Contain(orderNumber).And.Contain(name)
            .And.Contain($"/master-data/{(vendor ? "vendors" : "customers")}/{partyId}"));
        foreach (var permission in new[] { vendor ? "ReadVendor" : "ReadCustomer", vendor ? "ReadPurchaseOrder" : "ReadOrder" })
        {
            await using var restricted = configured.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            {
                services.RemoveAll<IOperationAuthorizer>();
                services.AddSingleton<IOperationAuthorizer>(new ResourceAccess(permission));
            }));
            using var denied = restricted.CreateClient();
            var unavailable = permission == "ReadVendor" || permission == "ReadCustomer" ? name : orderNumber;
            var deniedHtml = await denied.GetStringAsync(cash);
            var related = System.Text.RegularExpressions.Regex.Match(deniedHtml, "<dl aria-label=\"Related records\">[\\s\\S]*?</dl>").Value;
            Assert.That(related, Does.Contain("unavailable (missing or access denied).").And.Not.Contain(unavailable));
            Assert.That(deniedHtml, Does.Not.Contain(permission is "ReadVendor" or "ReadCustomer"
                ? $"/master-data/{(vendor ? "vendors" : "customers")}/{partyId}" : $"href=\"{order}\""));
            var token = Hidden(deniedHtml, "__RequestVerificationToken");
            using var invalid = await denied.PostAsync(cash, new FormUrlEncodedContent(new Dictionary<string, string>
            { ["__RequestVerificationToken"] = token, ["Date"] = "invalid-date", ["CommandId"] = Guid.NewGuid().ToString() }));
            Assert.That(invalid.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            var invalidRelated = System.Text.RegularExpressions.Regex.Match(await invalid.Content.ReadAsStringAsync(),
                "<dl aria-label=\"Related records\">[\\s\\S]*?</dl>").Value;
            Assert.That(invalidRelated, Does.Contain("unavailable (missing or access denied).").And.Not.Contain(unavailable));
        }
    }

    [Test]
    public async Task Payment_applications_show_invoice_numbers_and_hide_only_denied_references()
    {
        var setup = await BillSetup();
        await using var vendors = new DERP.Vendors.VendorsDbContext(ModuleContexts.Options<DERP.Vendors.VendorsDbContext>("vendors", connectionString));
        var number = (await vendors.Vendors.SingleAsync(v => v.Id == setup.Vendor)).Number;
        var payment = await Create("/procure-to-pay/payments/new", new()
        { ["Input.PartnerNumber"] = number, ["Input.Date"] = "2026-01-15", ["Input.Amount"] = "10", ["Input.Reference"] = "Batch application navigation" });
        await PostFund(payment);
        var invoiceIds = new List<Guid>();
        for (var i = 0; i < 2; i++)
        {
            var id = Guid.NewGuid();
            using var created = await BillApiPost("/api/fms/payables/invoices", new
            {
                id, vendorId = setup.Vendor, vendorInvoiceNumber = "NAV-" + i, invoiceDate = "2026-01-15",
                lines = new[] { new { accountId = setup.Expense, description = "Navigation bill", amount = 5m } }
            });
            await BillApiData(created);
            var path = "/procure-to-pay/invoices/" + id;
            await InvoiceAction(path, "Post");
            await InvoiceAction(path, "Apply", new() { ["Input.PaymentNumber"] = await FundNumber(payment), ["Input.Amount"] = "5" });
            invoiceIds.Add(id);
        }
        await using var ap = new DERP.Payables.PayablesDbContext(ModuleContexts.Options<DERP.Payables.PayablesDbContext>("payables", connectionString));
        var numbers = await ap.Invoices.ToDictionaryAsync(i => i.Id, i => i.Number);
        var html = await Get(payment);
        Assert.That(html, Does.Contain("No source order."));
        foreach (var id in invoiceIds) Assert.That(html, Does.Contain("Invoice " + numbers[id]).And.Contain("/procure-to-pay/invoices/" + id));
        await using var restricted = factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
        {
            services.RemoveAll<IOperationAuthorizer>();
            services.AddSingleton<IOperationAuthorizer>(new ResourceAccess("ReadVendorInvoice", invoiceIds[0]));
        }));
        using var denied = restricted.CreateClient();
        html = await denied.GetStringAsync(payment);
        Assert.That(html, Does.Contain("Invoice unavailable (missing or access denied).")
            .And.Not.Contain("Invoice " + numbers[invoiceIds[0]]).And.Not.Contain(invoiceIds[0].ToString())
            .And.Contain("Invoice " + numbers[invoiceIds[1]]));
    }
}
