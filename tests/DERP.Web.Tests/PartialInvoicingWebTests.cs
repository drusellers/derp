using System.Net;
using DERP.Migrations;
using Microsoft.EntityFrameworkCore;

namespace DERP.Web.Tests;

public sealed partial class WebWriteTests
{
    private async Task<(string Path, Guid SelectionId)> PartialInvoiceOrder(bool purchasing, string quantity = "3", string price = "0.335", bool splitReceipts = false)
    {
        var number = "PART-" + Guid.NewGuid().ToString("N")[..8];
        await Master(purchasing ? "vendors" : "customers", number, "Partial invoice partner");
        await Master("items", number, "Partial invoice item");
        if (purchasing)
        {
            await Master("warehouses", number, "Partial receiving");
            await Supplier(number, number, price);
        }
        var area = purchasing ? "procure-to-pay" : "order-to-cash";
        var path = await Create($"/{area}/orders/new", new() { ["Input.PartnerNumber"] = number, ["Input.Date"] = "2026-01-15" });
        await OrderAction(path, "AddLine", new() { ["Input.ItemNumber"] = number, ["Input.Quantity"] = quantity, ["Input.Price"] = price });
        await OrderAction(path, "Submit");
        var id = Guid.Parse(path.Split('/').Last());
        if (purchasing)
        {
            var payment = await Create("/procure-to-pay/payments/new", new()
            { ["Input.PartnerNumber"] = number, ["Input.Date"] = "2026-01-15", ["Input.Amount"] = "100", ["Input.Reference"] = "Already paid" });
            await PostFund(payment);
            await OrderAction(path, "AssignPayment", new() { ["Input.PaymentId"] = payment.Split('/').Last(), ["Input.PaymentMethod"] = "Bank transfer" });
            await OrderAction(path, "Receive", new() { ["Input.Quantity"] = splitReceipts ? "1" : quantity, ["Input.WarehouseCode"] = number });
            if (splitReceipts) await OrderAction(path, "Receive", new() { ["Input.Quantity"] = "2", ["Input.WarehouseCode"] = number });
            await using var po = new DERP.Purchasing.PurchasingDbContext(ModuleContexts.Options<DERP.Purchasing.PurchasingDbContext>("purchasing", connectionString));
            return (path, (await po.Receipts.Include(r => r.Lines).Where(r => r.PurchaseOrderId == id).OrderBy(r => r.Number).FirstAsync()).Lines.Single().Id);
        }
        await using var sales = new DERP.Sales.SalesDbContext(ModuleContexts.Options<DERP.Sales.SalesDbContext>("sales", connectionString));
        return (path, (await sales.SalesOrderLines.SingleAsync(l => l.SalesOrderId == id)).Id);
    }

    private static Dictionary<string, string> PartialRequest(Guid command, Guid selectionId, string quantity) => new()
    {
        ["Input.CommandId"] = command.ToString(), ["Input.Action"] = "PrepareInvoice", ["Input.Date"] = "2026-01-15",
        ["Input.VendorInvoiceNumber"] = "PART-" + command, ["InvoiceSelection.Mode"] = "Selected",
        [$"InvoiceSelection.Quantities[{selectionId}]"] = quantity
    };

    private async Task<(decimal Quantity, decimal Total, int Count)> PartialInvoiceTotals(bool purchasing, string path)
    {
        var id = Guid.Parse(path.Split('/').Last());
        if (purchasing)
        {
            await using var ap = new DERP.Payables.PayablesDbContext(ModuleContexts.Options<DERP.Payables.PayablesDbContext>("payables", connectionString));
            var invoices = await ap.Invoices.Include(i => i.Lines).Where(i => i.PurchaseOrderId == id && i.Status != DERP.Payables.DocumentStatus.Cancelled).ToListAsync();
            return (invoices.SelectMany(i => i.Lines).Sum(l => l.Quantity), invoices.Sum(i => i.Total), invoices.Count);
        }
        await using var ar = new DERP.Receivables.ReceivablesDbContext(ModuleContexts.Options<DERP.Receivables.ReceivablesDbContext>("receivables", connectionString));
        var salesInvoices = await ar.Invoices.Include(i => i.Lines).Where(i => i.SalesOrderId == id && i.Status != DERP.Receivables.DocumentStatus.Cancelled).ToListAsync();
        return (salesInvoices.SelectMany(i => i.Lines).Sum(l => l.Quantity), salesInvoices.Sum(i => i.Total), salesInvoices.Count);
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Partial_invoice_selection_reserves_replays_releases_and_conserves_rounded_value(bool purchasing)
    {
        var (path, line) = await PartialInvoiceOrder(purchasing);
        var field = $"InvoiceSelection.Quantities[{line}]";
        var html = await Get(path + "?operation=PrepareInvoice");
        Assert.That(html, Does.Contain("Remaining eligible").And.Contain("Reserved by drafts").And.Contain("Selected quantities below"));
        Assert.That(Hidden(html, field), Is.EqualTo("3"));
        var command = Guid.NewGuid();
        var request = PartialRequest(command, line, "1");
        string location;
        using (var prepared = await Post(path, request)) location = await AssertRedirect(prepared);
        using (var replay = await Post(path, request)) Assert.That(await AssertRedirect(replay), Is.EqualTo(location));
        Assert.That(await PartialInvoiceTotals(purchasing, path), Is.EqualTo((1m, 0.34m, 1)));
        Assert.That(Hidden(await Get(path + "?operation=PrepareInvoice"), field), Is.EqualTo("2"));
        using (var changed = await Post(path, PartialRequest(command, line, "2")))
            Assert.That(changed.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var blockedId = Guid.NewGuid();
        using (var over = await Post(path, PartialRequest(blockedId, line, "3")))
        {
            Assert.That(over.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            html = await over.Content.ReadAsStringAsync();
            Assert.That(Hidden(html, field), Is.EqualTo("3"));
            Assert.That(Hidden(html, "Input.CommandId"), Is.EqualTo(blockedId.ToString()));
            Assert.That(html, Does.Contain("value=\"Selected\" checked=\"checked\""));
        }
        Assert.That(await PartialInvoiceTotals(purchasing, path), Is.EqualTo((1m, 0.34m, 1)));
        var invoicePath = path.Split("/orders/")[0] + "/invoices/" + command;
        await InvoiceAction(invoicePath, "Cancel", new() { ["Input.Reason"] = "Release selected quantities" });
        Assert.That(Hidden(await Get(path + "?operation=PrepareInvoice"), field), Is.EqualTo("3"));
        var first = Guid.NewGuid();
        using (var prepared = await Post(path, PartialRequest(first, line, "1"))) await AssertRedirect(prepared);
        using (var remaining = await Post(path, PartialRequest(Guid.NewGuid(), line, "2"))) await AssertRedirect(remaining);
        Assert.That(await PartialInvoiceTotals(purchasing, path), Is.EqualTo((3m, 1.01m, 2)));
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Partial_invoice_selection_preserves_invalid_input_and_rejects_empty_negative_and_foreign_lines(bool purchasing)
    {
        var (path, line) = await PartialInvoiceOrder(purchasing);
        foreach (var quantity in new[] { "bad-quantity", "-1", "0", "" })
        {
            using var response = await Post(path, PartialRequest(Guid.NewGuid(), line, quantity));
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            var html = await response.Content.ReadAsStringAsync();
            Assert.That(Hidden(html, $"InvoiceSelection.Quantities[{line}]"), Is.EqualTo(quantity));
        }
        using var foreign = await Post(path, PartialRequest(Guid.NewGuid(), Guid.NewGuid(), "1"));
        Assert.That(foreign.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await PartialInvoiceTotals(purchasing, path), Is.EqualTo((0m, 0m, 0)));
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Unsafe_cent_splits_are_rejected_and_explicit_all_remaining_still_works(bool purchasing)
    {
        var (path, line) = await PartialInvoiceOrder(purchasing, quantity: "2", price: "0.005");
        var id = Guid.NewGuid();
        using (var unsafeSplit = await Post(path, PartialRequest(id, line, "1")))
        {
            Assert.That(unsafeSplit.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(Hidden(await unsafeSplit.Content.ReadAsStringAsync(), $"InvoiceSelection.Quantities[{line}]"), Is.EqualTo("1"));
        }
        Assert.That(await PartialInvoiceTotals(purchasing, path), Is.EqualTo((0m, 0m, 0)));
        var all = PartialRequest(id, line, "1");
        all["InvoiceSelection.Mode"] = "All";
        using (var prepared = await Post(path, all)) await AssertRedirect(prepared);
        using (var replay = await Post(path, all)) await AssertRedirect(replay);
        Assert.That(await PartialInvoiceTotals(purchasing, path), Is.EqualTo((2m, 0.01m, 1)));
    }

    [Test]
    public async Task Vendor_partial_selection_targets_receipt_lines_not_the_shared_order_line()
    {
        var (path, firstLine) = await PartialInvoiceOrder(true, splitReceipts: true);
        var orderId = Guid.Parse(path.Split('/').Last());
        await using var po = new DERP.Purchasing.PurchasingDbContext(ModuleContexts.Options<DERP.Purchasing.PurchasingDbContext>("purchasing", connectionString));
        var receipts = await po.Receipts.Include(r => r.Lines).Where(r => r.PurchaseOrderId == orderId).OrderBy(r => r.Number).ToListAsync();
        var secondLine = receipts[1].Lines.Single().Id;
        var request = PartialRequest(Guid.NewGuid(), secondLine, "1");
        request[$"InvoiceSelection.Quantities[{firstLine}]"] = "0";
        using (var response = await Post(path, request)) await AssertRedirect(response);
        await using var ap = new DERP.Payables.PayablesDbContext(ModuleContexts.Options<DERP.Payables.PayablesDbContext>("payables", connectionString));
        var selected = await ap.InvoiceLines.SingleAsync();
        Assert.That(selected.PurchaseReceiptLineId, Is.EqualTo(secondLine));
        Assert.That(selected.Quantity, Is.EqualTo(1));
        var html = await Get(path + "?operation=PrepareInvoice");
        Assert.That(html, Does.Contain("Receipt " + receipts[0].Number).And.Contain("Receipt " + receipts[1].Number));
        Assert.That(Hidden(html, $"InvoiceSelection.Quantities[{firstLine}]"), Is.EqualTo("1"));
        Assert.That(Hidden(html, $"InvoiceSelection.Quantities[{secondLine}]"), Is.EqualTo("1"));
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Competing_browser_partial_preparations_cannot_reserve_the_same_remaining_quantity(bool purchasing)
    {
        var (path, line) = await PartialInvoiceOrder(purchasing);
        // Capture antiforgery before racing only the two command submissions.
        var token = Hidden(await Get(path + "?operation=PrepareInvoice"), "__RequestVerificationToken");
        async Task<HttpResponseMessage> Prepare()
        {
            var request = PartialRequest(Guid.NewGuid(), line, "2");
            request["__RequestVerificationToken"] = token;
            return await client.PostAsync(path, new FormUrlEncodedContent(request));
        }
        var responses = await Task.WhenAll(Prepare(), Prepare());
        try
        {
            Assert.That(responses.Count(r => r.StatusCode == HttpStatusCode.Redirect), Is.EqualTo(1));
            Assert.That(responses.Count(r => r.StatusCode == HttpStatusCode.OK), Is.EqualTo(1));
            Assert.That((await PartialInvoiceTotals(purchasing, path)).Quantity, Is.EqualTo(2));
        }
        finally { foreach (var response in responses) response.Dispose(); }
    }
}
