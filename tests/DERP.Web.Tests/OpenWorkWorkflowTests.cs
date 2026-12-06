using DERP.Web.Operations;
using System.Net;
using DERP.Abstractions;
using DERP.GL;
using DERP.Sales;
using DERP.Web.Processes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace DERP.Web.Tests;

public sealed partial class WebWriteTests
{
    private async Task<WorkSection> Work(string role, string section, int page = 1)
    {
        using var scope = factory.Services.CreateScope();
        var query = new DefaultHttpContext();
        query.Request.QueryString = new("?" + section + "Page=" + page);
        var result = (await scope.ServiceProvider.GetRequiredService<OpenWorkQuery>()
            .Load(role, query.Request.Query, CancellationToken.None)).Single(s => s.Id == section);
        Assert.That(result.Unavailable, Is.False, role + "/" + section);
        return result;
    }

    private async Task<WorkRow?> FindWork(string role, string section, Guid id)
    {
        for (var page = 1; ; page++)
        {
            var work = await Work(role, section, page);
            var row = work.Rows.FirstOrDefault(r => r.Link.Id == id);
            if (row is not null || !work.HasNext) return row;
        }
    }

    [Test]
    public async Task Open_work_follows_partial_receiving_shipping_billing_and_both_sides_of_settlement()
    {
        const string customer = "OW-FLOW-C", vendor = "OW-FLOW-V", item = "OW-FLOW-I", warehouse = "OW-FLOW-L";
        await Master("customers", customer, "Open work customer");
        await Master("vendors", vendor, "Open work vendor");
        await Master("items", item, "Open work item");
        await Master("warehouses", warehouse, "Open work warehouse");
        await Supplier(vendor, item, "10");
        Guid Id(string path) => Guid.Parse(path.Split('/').Last());
        var purchase = await Create("/procure-to-pay/orders/new", new() { ["Input.PartnerNumber"] = vendor, ["Input.Date"] = "2026-01-15" });
        await OrderAction(purchase, "AddLine", new() { ["Input.ItemNumber"] = item, ["Input.Quantity"] = "2", ["Input.Price"] = "10" });
        await OrderAction(purchase, "Submit");
        await OrderAction(purchase, "Schedule", new() { ["Input.WarehouseCode"] = warehouse });
        var payment = await Create("/procure-to-pay/payments/new", new()
        {
            ["Input.PartnerNumber"] = vendor, ["Input.Date"] = "2026-01-15", ["Input.Amount"] = "20", ["Input.Reference"] = "Open work payment"
        });
        Assert.That(await FindWork("payables", "draft-cash", Id(payment)), Is.Not.Null);
        await PostFund(payment);
        Assert.That(await FindWork("payables", "draft-cash", Id(payment)), Is.Null);
        Assert.That(await FindWork("payables", "unapplied-cash", Id(payment)), Is.Not.Null);
        await OrderAction(purchase, "AssignPayment", new() { ["Input.PaymentId"] = Id(payment).ToString(), ["Input.PaymentMethod"] = "CreditCard" });
        Assert.That(await FindWork("warehouse", "receiving", Id(purchase)), Is.Not.Null);
        await OrderAction(purchase, "Receive", new() { ["Input.WarehouseCode"] = warehouse, ["Input.Quantity"] = "1" });
        Assert.That(await FindWork("warehouse", "receiving", Id(purchase)), Is.Not.Null);
        Assert.That(await FindWork("payables", "billing", Id(purchase)), Is.Not.Null);
        var vendorInvoice = await OrderAction(purchase, "PrepareInvoice", new() { ["Input.VendorInvoiceNumber"] = "OW-PARTIAL-1" });
        Assert.That(await FindWork("payables", "billing", Id(purchase)), Is.Null, "Draft bill reserves only received quantities");
        await OrderAction(purchase, "Receive", new() { ["Input.WarehouseCode"] = warehouse, ["Input.Quantity"] = "1" });
        Assert.That(await FindWork("warehouse", "receiving", Id(purchase)), Is.Null);
        Assert.That(await FindWork("payables", "billing", Id(purchase)), Is.Not.Null, "Later receipt becomes billable independently");
        await InvoiceAction(vendorInvoice, "Post");
        var vendorInvoice2 = await OrderAction(purchase, "PrepareInvoice", new() { ["Input.VendorInvoiceNumber"] = "OW-PARTIAL-2" });
        await InvoiceAction(vendorInvoice2, "Post");
        Assert.That(await FindWork("purchasing", "close-orders", Id(purchase)), Is.Not.Null);
        var paymentNumber = await FundNumber(payment);
        await InvoiceAction(vendorInvoice, "Apply", new() { ["Input.PaymentNumber"] = paymentNumber, ["Input.Amount"] = "5" });
        Assert.That((await FindWork("payables", "open-invoices", Id(vendorInvoice)))!.Reason, Does.Contain("5.00 outstanding"));
        await InvoiceAction(vendorInvoice, "Apply", new() { ["Input.PaymentNumber"] = paymentNumber, ["Input.Amount"] = "5" });
        Assert.That(await FindWork("payables", "open-invoices", Id(vendorInvoice)), Is.Null);
        await InvoiceAction(vendorInvoice2, "Apply", new() { ["Input.PaymentNumber"] = paymentNumber, ["Input.Amount"] = "10" });
        Assert.That(await FindWork("payables", "unapplied-cash", Id(payment)), Is.Null);
        await OrderAction(purchase, "Close");
        Assert.That(await FindWork("purchasing", "close-orders", Id(purchase)), Is.Null);

        var sale = await Create("/order-to-cash/orders/new", new() { ["Input.PartnerNumber"] = customer, ["Input.Date"] = "2026-01-15" });
        await OrderAction(sale, "AddLine", new() { ["Input.ItemNumber"] = item, ["Input.Quantity"] = "2", ["Input.Price"] = "20" });
        await OrderAction(sale, "Submit");
        var receipt = await Create("/order-to-cash/receipts/new", new()
        {
            ["Input.PartnerNumber"] = customer, ["Input.Date"] = "2026-01-15", ["Input.Amount"] = "40", ["Input.Reference"] = "Open work receipt"
        });
        Assert.That(await FindWork("receivables", "draft-cash", Id(receipt)), Is.Not.Null);
        await PostFund(receipt);
        await OrderAction(sale, "AssignPayment", new() { ["Input.PaymentId"] = Id(receipt).ToString(), ["Input.PaymentMethod"] = "CreditCard" });
        Assert.That((await FindWork("warehouse", "shipping", Id(sale)))!.Reason, Does.Contain("Schedule needed"));
        await OrderAction(sale, "Schedule", new() { ["Input.WarehouseCode"] = warehouse });
        await OrderAction(sale, "Ship", new() { ["Input.WarehouseCode"] = warehouse, ["Input.Quantity"] = "1" });
        Assert.That(await FindWork("warehouse", "shipping", Id(sale)), Is.Not.Null);
        await OrderAction(sale, "Ship", new() { ["Input.WarehouseCode"] = warehouse, ["Input.Quantity"] = "1" });
        Assert.That(await FindWork("warehouse", "shipping", Id(sale)), Is.Null);
        Assert.That(await FindWork("planning", "demand-schedules", Id(sale)), Is.Null, "Fully shipped lines leave planning, even with a past schedule");
        var invoice = await OrderAction(sale, "PrepareInvoice");
        Assert.That(await FindWork("receivables", "billing", Id(sale)), Is.Null);
        Assert.That(await FindWork("receivables", "draft-invoices", Id(invoice)), Is.Not.Null);
        await InvoiceAction(invoice, "Post");
        var receiptNumber = await FundNumber(receipt);
        await InvoiceAction(invoice, "Apply", new() { ["Input.ReceiptNumber"] = receiptNumber, ["Input.Amount"] = "10" });
        Assert.That((await FindWork("receivables", "open-invoices", Id(invoice)))!.Reason, Does.Contain("30.00 outstanding"));
        Assert.That((await FindWork("receivables", "unapplied-cash", Id(receipt)))!.Reason, Does.Contain("30.00 unapplied"));
        await InvoiceAction(invoice, "Apply", new() { ["Input.ReceiptNumber"] = receiptNumber, ["Input.Amount"] = "30" });
        Assert.That(await FindWork("receivables", "open-invoices", Id(invoice)), Is.Null);
        Assert.That(await FindWork("receivables", "unapplied-cash", Id(receipt)), Is.Null);
        await OrderAction(sale, "Close");
        Assert.That(await FindWork("sales", "draft-orders", Id(sale)), Is.Null);
    }

    [Test]
    public async Task Open_work_exact_counts_pagination_off_page_denial_and_no_mutation()
    {
        var path = await Master("customers", "OW-PAGES-C", "Queue customer");
        var customerId = Guid.Parse(System.Text.RegularExpressions.Regex.Match(path, @"[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}").Value);
        var before = (await Work("sales", "draft-orders")).Count;
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SalesDbContext>();
        var drafts = Enumerable.Range(0, 25).Select(_ => new SalesOrder(customerId, new DateOnly(1900, 1, 1))).ToArray();
        db.AddRange(drafts);
        await db.SaveChangesAsync();
        var first = await Work("sales", "draft-orders");
        var second = await Work("sales", "draft-orders", 2);
        Assert.That(first.Count, Is.EqualTo(before + 25));
        Assert.That(first.Rows.Count, Is.EqualTo(20));
        Assert.That(first.HasNext, Is.True);
        Assert.That(first.Rows.Select(r => r.Id).Intersect(second.Rows.Select(r => r.Id)), Is.Empty);
        var repeated = await Work("sales", "draft-orders");
        Assert.That(repeated.Rows.Select(r => r.Id), Is.EqualTo(first.Rows.Select(r => r.Id)));
        var deniedId = second.Rows.First(r => drafts.Any(d => d.Id == r.Id)).Id;
        await using var restricted = factory.WithWebHostBuilder(b => b.ConfigureServices(s =>
            s.AddSingleton<IOperationAuthorizer>(new WorkReadAccess(deniedId))));
        using var restrictedScope = restricted.Services.CreateScope();
        var result = await restrictedScope.ServiceProvider.GetRequiredService<OpenWorkQuery>().Load("sales", new QueryCollection(), CancellationToken.None);
        var unavailable = result.Single(section => section.Id == "draft-orders");
        Assert.That(unavailable.Unavailable, Is.True);
        Assert.That(unavailable.Count, Is.Null);
        Assert.That(unavailable.Rows, Is.Empty);
        using var restrictedClient = restricted.CreateClient();
        var deniedHtml = await restrictedClient.GetStringAsync("/open-work?role=sales");
        Assert.That(deniedHtml, Does.Contain("Work unavailable.").And.Not.Contain("matching documents"));
        using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        async Task<string> Snapshot()
        {
            await using var command = new NpgsqlCommand("""
                SELECT concat_ws(',',
                    (SELECT count(*) FROM stock.movements), (SELECT count(*) FROM gl.journal_entries),
                    (SELECT count(*) FROM sales.order_operations), (SELECT count(*) FROM planning.proposal_operations),
                    (SELECT string_agg(id::text || version::text, ',' ORDER BY id) FROM sales.sales_orders))
                """, connection);
            return (string)(await command.ExecuteScalarAsync())!;
        }
        var snapshot = await Snapshot();
        foreach (var role in ErpRoles.All) await Get("/open-work?role=" + role.Id);
        using (var selected = await Post("/open-work?handler=SelectRole", new() { ["workspaceRole"] = "sales" })) await AssertRedirect(selected);
        Assert.That(await Snapshot(), Is.EqualTo(snapshot));
        var html = await Get("/open-work?role=sales&draft-ordersPage=2");
        Assert.That(html, Does.Contain("page 2").And.Contain("draft-ordersPage=1").And.Contain("operation=Submit"));
        Assert.That(html, Does.Not.Contain("Work unavailable."));
        using var invalid = await client.GetAsync("/open-work?role=sales&draft-ordersPage=0");
        Assert.That(invalid.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [Test]
    public async Task Open_work_keeps_line_tasks_independent_handles_date_boundaries_and_partial_billing()
    {
        await Master("customers", "OW-DATE-C", "Date boundary customer");
        await Master("items", "OW-DATE-I", "Date boundary item");
        await Master("warehouses", "OW-DATE-L", "Date boundary warehouse");
        var sale = await Create("/order-to-cash/orders/new", new() { ["Input.PartnerNumber"] = "OW-DATE-C", ["Input.Date"] = "2026-01-15" });
        var id = Guid.Parse(sale.Split('/').Last());
        using (var blocked = await Post(sale, new() { ["Input.CommandId"] = Guid.NewGuid().ToString(), ["Input.Action"] = "Submit" }))
            Assert.That(blocked.StatusCode, Is.EqualTo(HttpStatusCode.OK)); // Empty orders remain Draft, not human-rejected.
        Assert.That((await FindWork("sales", "draft-orders", id))!.Link.Operation, Is.EqualTo("Submit"));
        for (var line = 0; line < 2; line++)
            await OrderAction(sale, "AddLine", new() { ["Input.ItemNumber"] = "OW-DATE-I", ["Input.Quantity"] = "2", ["Input.Price"] = "10" });
        await OrderAction(sale, "Submit");
        await OrderAction(sale, "Schedule", new() { ["Input.WarehouseCode"] = "OW-DATE-L", ["Input.Date"] = "2026-01-15" });
        using var scope = factory.Services.CreateScope();
        OpenWorkQuery At(DateOnly date) => new(
            scope.ServiceProvider.GetRequiredService<NpgsqlDataSource>(),
            scope.ServiceProvider.GetRequiredService<IOperationAuthorizer>(), new WorkClock(date),
            scope.ServiceProvider.GetRequiredService<DERP.Planning.PurchaseProposalOperations>(),
            scope.ServiceProvider.GetRequiredService<DERP.FunctionalDesign.FunctionalDesignOperations>(),
            scope.ServiceProvider.GetRequiredService<DERP.Inventory.InventoryDbContext>(),
            scope.ServiceProvider.GetRequiredService<DERP.Warehouse.WarehouseDbContext>());
        async Task<WorkRow[]> Rows(OpenWorkQuery query, string role, string queue)
        {
            var found = new List<WorkRow>();
            for (var page = 1; ; page++)
            {
                var context = new DefaultHttpContext();
                context.Request.QueryString = new("?" + queue + "Page=" + page);
                var section = (await query.Load(role, context.Request.Query, CancellationToken.None)).Single(s => s.Id == queue);
                Assert.That(section.Unavailable, Is.False);
                found.AddRange(section.Rows.Where(r => r.Link.Id == id));
                if (!section.HasNext) return found.ToArray();
            }
        }
        var today = At(new DateOnly(2026, 1, 15));
        var tomorrow = At(new DateOnly(2026, 1, 16));
        Assert.That(await Rows(today, "planning", "demand-schedules"), Has.Length.EqualTo(1), "Only the missing schedule is work today");
        Assert.That(await Rows(tomorrow, "planning", "demand-schedules"), Has.Length.EqualTo(2), "Past-date and missing tasks stay distinct");
        Assert.That(await Rows(tomorrow, "warehouse", "shipping"), Has.Length.EqualTo(1), "Warehouse counts owning documents, not lines");
        var db = scope.ServiceProvider.GetRequiredService<SalesDbContext>();
        var lineIds = await db.SalesOrderLines.Where(l => l.SalesOrderId == id).OrderBy(l => l.LineNumber).Select(l => l.Id).ToArrayAsync();
        var workflow = await scope.ServiceProvider.GetRequiredService<WebBusinessOperations>().Sales(false, CancellationToken.None);
        var first = await workflow.PrepareInvoice(Guid.NewGuid(), id, new DateOnly(2026, 1, 15), quantities: new Dictionary<Guid, decimal> { [lineIds[0]] = 1 });
        Assert.That(await FindWork("receivables", "billing", id), Is.Not.Null);
        await workflow.PrepareInvoice(Guid.NewGuid(), id, new DateOnly(2026, 1, 15),
            quantities: new Dictionary<Guid, decimal> { [lineIds[0]] = 1, [lineIds[1]] = 2 });
        Assert.That(await FindWork("receivables", "billing", id), Is.Null);
        await workflow.CancelDraftInvoice(Guid.NewGuid(), first.Id, "Release partial coverage");
        Assert.That(await FindWork("receivables", "billing", id), Is.Not.Null);
        var cancelled = await Create("/order-to-cash/orders/new", new() { ["Input.PartnerNumber"] = "OW-DATE-C", ["Input.Date"] = "2026-01-15" });
        await OrderAction(cancelled, "Cancel", new() { ["Input.Reason"] = "Withdraw draft" });
        Assert.That(await FindWork("sales", "draft-orders", Guid.Parse(cancelled.Split('/').Last())), Is.Null);
    }

    [Test]
    public async Task Open_work_accounting_excludes_integration_drafts()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<GlDbContext>();
        var manual = new JournalEntry(new DateOnly(1900, 1, 1), "Open work manual");
        var source = new JournalEntry(new DateOnly(1900, 1, 1), "Open work source", "Sales", Guid.NewGuid().ToString());
        db.AddRange(manual, source);
        await db.SaveChangesAsync();
        Assert.That(await FindWork("accounting", "journals", manual.Id), Is.Not.Null);
        Assert.That(await FindWork("accounting", "journals", source.Id), Is.Null);
        var html = await Get("/open-work?role=accounting");
        Assert.That(html, Does.Contain("Review trial balance and reconcile"));
        Assert.That(html, Does.Not.Contain("Open work source"));
    }

    [Test]
    public async Task Open_work_renders_saved_proposal_links_and_preserves_other_section_pages()
    {
        const string item = "OW-PROP-I", warehouse = "OW-PROP-L", vendor = "OW-PROP-V", customer = "OW-PROP-C";
        var itemPath = await Master("items", item, "Work proposal item");
        var locationPath = await Master("warehouses", warehouse, "Work proposal warehouse");
        await Master("vendors", vendor, "Work proposal vendor");
        await Master("customers", customer, "Work proposal customer");
        await Supplier(vendor, item, "5");
        var sale = await Create("/order-to-cash/orders/new", new() { ["Input.PartnerNumber"] = customer, ["Input.Date"] = "2026-01-15" });
        await OrderAction(sale, "AddLine", new() { ["Input.ItemNumber"] = item, ["Input.Quantity"] = "8", ["Input.Price"] = "10" });
        await OrderAction(sale, "Submit");
        await OrderAction(sale, "Schedule", new() { ["Input.WarehouseCode"] = warehouse });
        Guid Id(string path) => Guid.Parse(System.Text.RegularExpressions.Regex.Match(path, @"[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}").Value);
        using var scope = factory.Services.CreateScope();
        var proposals = scope.ServiceProvider.GetRequiredService<DERP.Planning.PurchaseProposalOperations>();
        var request = new DERP.Planning.ProposalRefresh(Guid.NewGuid(), Id(itemPath), Id(locationPath), new DateOnly(2026, 1, 15));
        var proposalId = (await proposals.Refresh(request)).ProposalIds.Single();
        var html = await Get("/open-work?role=purchasing");
        Assert.That(WebUtility.HtmlDecode(html), Does.Contain(item + " · Work proposal item").And.Contain(warehouse + " · Work proposal warehouse"));
        Assert.That(html, Does.Contain("href=\"/planning/proposals/" + proposalId + "\""));
        var refreshed = await proposals.Refresh(request with { CommandId = Guid.NewGuid() });
        Assert.That(await FindWork("purchasing", "proposals", proposalId), Is.Null);
        Assert.That(await FindWork("purchasing", "proposals", refreshed.ProposalIds.Single()), Is.Not.Null);
        html = await Get("/open-work?role=warehouse&shippingPage=3&receivingPage=2");
        var receiving = System.Text.RegularExpressions.Regex.Match(html, """<section[^>]*id="receiving"[\s\S]*?</section>""").Value;
        Assert.That(receiving, Does.Contain("shippingPage=3").And.Contain("receivingPage=1"));
        Assert.That(receiving, Does.Contain("No matching work"));
    }

    private sealed class WorkClock(DateOnly date) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));
    }

    private sealed class WorkReadAccess(Guid deniedId) : IOperationAuthorizer
    {
        public Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken cancellationToken = default) =>
            Task.FromResult(resourceId != deniedId);
    }
}
