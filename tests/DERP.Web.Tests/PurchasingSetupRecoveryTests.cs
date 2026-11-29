using System.Net;
using DERP.Migrations;
using DERP.Payables;
using DERP.Purchasing;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using DERP.Abstractions;

namespace DERP.Web.Tests;

public sealed partial class WebWriteTests
{
    [TestCase("")]
    [TestCase("MISSING")]
    [TestCase("4000")]
    public async Task Purchasing_payment_setup_failure_links_to_purchasing_and_retry_posts_once(string account)
    {
        var path = await CashDraft(true);
        await using var unconfigured = new DerpWebApiTests.DerpWebApplicationFactory(new Dictionary<string, string?>
        { ["ConnectionStrings:Derp"] = connectionString, ["Purchasing:Accounts:Payables"] = account, ["Purchasing:Accounts:Cash"] = "1000" });
        var previous = client;
        using var recovery = unconfigured.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var command = Guid.NewGuid().ToString();
        client = recovery;
        try
        {
            using var blocked = await Post(path, new() { ["CommandId"] = command, ["Date"] = "2026-01-15" });
            var html = await blocked.Content.ReadAsStringAsync();
            Assert.That(html, Does.Contain("Configure purchasing posting accounts").And.Contain("href=\"/settings/purchase-posting\""));
            Assert.That(html, Does.Not.Contain(">Configure sales posting accounts"));
            Assert.That(Hidden(html, "CommandId"), Is.EqualTo(command));
            Assert.That(Hidden(html, "Date"), Is.EqualTo("2026-01-15"));
            await AssertDraftHasNoJournal(true, false, Guid.Parse(path.Split('/').Last()));
        }
        finally { client = previous; }
        // The same caller identity succeeds after setup recovery, with no duplicate cash journal.
        for (var i = 0; i < 2; i++)
            using (var posted = await Post(path, new() { ["CommandId"] = command, ["Date"] = "2026-01-15" }))
                await AssertRedirect(posted);
        await using var ap = new PayablesDbContext(ModuleContexts.Options<PayablesDbContext>("payables", connectionString));
        var id = Guid.Parse(path.Split('/').Last());
        Assert.That(await ap.Operations.CountAsync(o => o.Id == Guid.Parse(command)), Is.EqualTo(1));
    }

    [Test]
    public async Task Purchasing_receipt_links_use_stock_movement_ids_and_respect_history_read_permission()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var vendor = "LINK-V-" + suffix;
        var item = "LINK-I-" + suffix;
        var warehouse = "LINK-L-" + suffix;
        await Master("vendors", vendor, "Movement link vendor");
        await Master("items", item, "Movement link item");
        await Master("warehouses", warehouse, "Movement link warehouse");
        await Supplier(vendor, item, "10");
        var order = await Create("/procure-to-pay/orders/new", new()
        { ["Input.PartnerNumber"] = vendor, ["Input.Date"] = "2026-01-15" });
        await OrderAction(order, "AddLine", new() { ["Input.ItemNumber"] = item, ["Input.Quantity"] = "1", ["Input.Price"] = "10" });
        await OrderAction(order, "Submit");
        var payment = await Create("/procure-to-pay/payments/new", new()
        { ["Input.PartnerNumber"] = vendor, ["Input.Date"] = "2026-01-15", ["Input.Amount"] = "10", ["Input.Reference"] = "Funding" });
        using (var posted = await Post(payment, new() { ["CommandId"] = Guid.NewGuid().ToString(), ["Date"] = "2026-01-15" }))
            await AssertRedirect(posted);
        await OrderAction(order, "AssignPayment", new() { ["Input.PaymentId"] = payment.Split('/').Last(), ["Input.PaymentMethod"] = "BankTransfer" });
        await OrderAction(order, "Receive", new() { ["Input.WarehouseCode"] = warehouse, ["Input.Quantity"] = "1" });
        await using var purchasing = new PurchasingDbContext(ModuleContexts.Options<PurchasingDbContext>("purchasing", connectionString));
        var orderId = Guid.Parse(order.Split('/').Last());
        var receipt = await purchasing.Receipts.Include(r => r.Lines).ThenInclude(l => l.Bins).SingleAsync(r => r.PurchaseOrderId == orderId);
        var receiptLine = receipt.Lines.Single();
        var line = receiptLine.Bins.Single();
        var html = await Get(order);
        Assert.That(html, Does.Contain("href=\"/stock/movements/" + line.StockMovementId + "\"").And.Contain("Stock receipt").And.Contain(receipt.Number));
        Assert.That(html, Does.Not.Contain("href=\"/stock/movements/" + line.Id + "\""));
        Assert.That(await Get("/stock/movements/" + line.StockMovementId), Does.Contain("Movement link item"));

        await using var deniedFactory = factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
        {
            services.RemoveAll<IOperationAuthorizer>();
            services.AddSingleton<IOperationAuthorizer>(new ResourceAccess("ReadStockHistory", line.StockMovementId));
        }));
        using var denied = deniedFactory.CreateClient();
        var deniedHtml = await denied.GetStringAsync(order);
        Assert.That(deniedHtml, Does.Contain("Stock movement unavailable").And.Not.Contain("href=\"/stock/movements/" + line.StockMovementId));
    }
}
