using DERP.Abstractions;
using DERP.GL;
using DERP.Inventory;
using DERP.Warehouse;
using DERP.Payables;
using DERP.Purchasing;
using DERP.Stock;
using DERP.Vendors;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

using DERP.OrderToCash;
using DERP.ProcureToPay;

namespace DERP.Accounting.Tests;

public sealed partial class PurchasingAccountingTests
{
    private async Task Sql(string sql)
    {
        await using var connection = new NpgsqlConnection(connectionString); await connection.OpenAsync();
        await using var cmd = new NpgsqlCommand(sql,connection); await cmd.ExecuteNonQueryAsync();
    }
    private static async Task<bool> Attempt(Func<Task> command)
    {
        try { await command(); return true; }
        catch (OperationBlockedException) { return false; }
    }
    [Test]
    public async Task Competing_receipts_and_duplicate_commands_do_not_double_receive()
    {
        await EnsureReceiptSchedule();
        var results = await Task.WhenAll(Attempt(async () => await Receive(7)),Attempt(async () => await Receive(7)));
        Assert.That(results.Count(r => r),Is.EqualTo(1));
        var id = Guid.NewGuid();
        var retries = await Task.WhenAll(Enumerable.Range(0,4).Select(_ => workflow.ReceivePurchaseOrder(id,order.Id,Date,[new(lineId,warehouse.DefaultBinId,3)])));
        Assert.That(retries.Select(r => r.Id).Distinct().Count(),Is.EqualTo(1));
        Assert.That(await Stock.Movements.SumAsync(m => m.Quantity),Is.EqualTo(10));
        Assert.That(await Po.Receipts.CountAsync(),Is.EqualTo(2));
        Assert.That((await workflow.ReconcileReceiving(Date)).Difference,Is.Zero);
    }
    [Test]
    public async Task Competing_invoice_reservations_and_payment_applications_are_bounded()
    {
        await Receive();
        var results = await Task.WhenAll(Attempt(async () => await Prepare("A")),Attempt(async () => await Prepare("B")));
        Assert.That(results.Count(r => r),Is.EqualTo(1));
        var invoice = await Ap.Invoices.SingleAsync();
        await workflow.PostVendorInvoice(Guid.NewGuid(),invoice.Id,Date);
        var payment = await Pay(50);
        var apps = await Task.WhenAll(Attempt(async () => await workflow.ApplyVendorPayment(Guid.NewGuid(),invoice.Id,payment.Id,40,Date)),
            Attempt(async () => await workflow.ApplyVendorPayment(Guid.NewGuid(),invoice.Id,payment.Id,40,Date)));
        Assert.That(apps.Count(r => r),Is.EqualTo(1));
        Assert.That(await Ap.Applications.SumAsync(a => a.Amount),Is.EqualTo(40));
        Assert.That((await workflow.Reconcile(Date)).Difference,Is.Zero);
    }
    [TestCase("receipt")]
    [TestCase("history")]
    public async Task Receiving_failure_rolls_back_stock_receipt_accrual_and_evidence(string failAt)
    {
        await EnsureReceiptSchedule();
        var table = failAt == "receipt" ? "purchase_receipts" : "purchase_operations";
        await Sql($"""
            CREATE FUNCTION purchasing.fail_receipt() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN RAISE EXCEPTION 'Injected receiving failure'; END $$;
            CREATE TRIGGER fail_receipt BEFORE INSERT ON purchasing.{table} FOR EACH ROW EXECUTE FUNCTION purchasing.fail_receipt();
            """);
        Assert.ThrowsAsync<DbUpdateException>(async () => await Receive());
        Assert.That(await Stock.Movements.CountAsync(),Is.Zero);
        Assert.That(await Po.Receipts.CountAsync(),Is.Zero);
        Assert.That(await Gl.JournalEntries.CountAsync(),Is.Zero);
        Assert.That(await Po.Operations.CountAsync(),Is.EqualTo(5));
    }
    [TestCase("invoice")]
    [TestCase("history")]
    public async Task Vendor_invoice_failure_rolls_back_payable_and_gl(string failAt)
    {
        await Receive(); var invoice = await Prepare();
        var table = failAt == "invoice" ? "invoices" : "operations";
        var mutation = failAt == "invoice" ? "UPDATE" : "INSERT";
        await Sql($"""
            CREATE FUNCTION payables.fail_post() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN RAISE EXCEPTION 'Injected posting failure'; END $$;
            CREATE TRIGGER fail_post BEFORE {mutation} ON payables.{table} FOR EACH ROW EXECUTE FUNCTION payables.fail_post();
            """);
        Assert.ThrowsAsync<DbUpdateException>(async () => await workflow.PostVendorInvoice(Guid.NewGuid(),invoice.Id,Date));
        Assert.That(await Gl.JournalEntries.CountAsync(),Is.EqualTo(1));
        Assert.That((await Ap.Invoices.SingleAsync()).Status,Is.EqualTo(DocumentStatus.Draft));
        Assert.That((await workflow.ReconcileReceiving(Date)).Subledger,Is.EqualTo(50));
    }
    [Test]
    public async Task Receipt_rounding_residual_clears_even_after_split_draft_cancellation()
    {
        var smallOrder = await workflow.CreatePurchaseOrder(Guid.NewGuid(),vendor.Id,Date);
        await workflow.AddPurchaseOrderLine(Guid.NewGuid(),smallOrder.Id,item.Id,3,0.3333m);
        var smallLine = (await workflow.OrderLineage(smallOrder.Id)).Lines.Single().OrderLineId;
        await workflow.SubmitAndApprovePurchaseOrder(Guid.NewGuid(),smallOrder.Id);
        await workflow.SchedulePurchaseOrderLine(Guid.NewGuid(), smallOrder.Id, smallLine, warehouse.Id, Date);
        var receipt = await workflow.ReceivePurchaseOrder(Guid.NewGuid(),smallOrder.Id,Date,[new(smallLine,warehouse.DefaultBinId,3)]);
        var receiptLineId = receipt.Lines.Single().Id;
        Assert.That(receipt.Total,Is.EqualTo(1));
        var first = await workflow.PrepareVendorInvoice(Guid.NewGuid(),smallOrder.Id,"S-1",Date,Date,new Dictionary<Guid,decimal> { [receiptLineId] = 1 });
        var second = await workflow.PrepareVendorInvoice(Guid.NewGuid(),smallOrder.Id,"S-2",Date,Date,new Dictionary<Guid,decimal> { [receiptLineId] = 1 });
        await workflow.CancelDraftVendorInvoice(Guid.NewGuid(),first.Id,"Reallocate");
        var final = await workflow.PrepareVendorInvoice(Guid.NewGuid(),smallOrder.Id,"S-3",Date,Date);
        Assert.That(second.Total + final.Total,Is.EqualTo(receipt.Total));
        await workflow.PostVendorInvoice(Guid.NewGuid(),second.Id,Date);
        await workflow.PostVendorInvoice(Guid.NewGuid(),final.Id,Date);
        var report = await workflow.ReceivedNotInvoiced(Date);
        Assert.That(report.Lines.Single().UninvoicedQuantity,Is.Zero);
        Assert.That(report.Lines.Single().UninvoicedValue,Is.Zero);
        Assert.That((await workflow.ReconcileReceiving(Date)).Difference,Is.Zero);
    }
    [Test]
    public async Task One_receipt_can_receive_several_items_and_warehouses_atomically()
    {
        var newOrder = await workflow.CreatePurchaseOrder(Guid.NewGuid(),vendor.Id,Date);
        var otherItem = new Item("Other item"); var inventory = contexts.OfType<InventoryDbContext>().Single(); inventory.Add(otherItem); await inventory.SaveChangesAsync();
        var otherWarehouse = new WarehouseFacility("Overflow"); var warehouses = contexts.OfType<WarehouseDbContext>().Single(); warehouses.Add(otherWarehouse); await warehouses.SaveChangesAsync();
        await workflow.AddPurchaseOrderLine(Guid.NewGuid(),newOrder.Id,item.Id,4,2);
        await workflow.SetSupplierItem(vendor.Id, otherItem.Id, 0, 3, "OTHER");
        await workflow.AddPurchaseOrderLine(Guid.NewGuid(),newOrder.Id,otherItem.Id,3,3);
        var lines = (await workflow.OrderLineage(newOrder.Id)).Lines;
        await workflow.SubmitAndApprovePurchaseOrder(Guid.NewGuid(),newOrder.Id);
        var splitBin = warehouse.AddBin("SPLIT", "Split storage"); warehouses.Add(splitBin); await warehouses.SaveChangesAsync();
        await workflow.SchedulePurchaseOrderLine(Guid.NewGuid(), newOrder.Id, lines[0].OrderLineId, warehouse.Id, Date);
        await workflow.SchedulePurchaseOrderLine(Guid.NewGuid(), newOrder.Id, lines[1].OrderLineId, otherWarehouse.Id, Date);
        var receipt = await workflow.ReceivePurchaseOrder(Guid.NewGuid(),newOrder.Id,Date,
            [new(lines[0].OrderLineId,warehouse.DefaultBinId,2),new(lines[0].OrderLineId,splitBin.Id,2),new(lines[1].OrderLineId,otherWarehouse.DefaultBinId,3)]);
        Assert.That(receipt.Lines,Has.Count.EqualTo(2));
        Assert.That(receipt.Lines.Sum(l => l.Bins.Count), Is.EqualTo(3));
        Assert.That(receipt.Total,Is.EqualTo(17));
        Assert.That(await Stock.Movements.CountAsync(),Is.EqualTo(3));
        var stock = new StockOperations(source,new Actor("purchase-test"),new FixedTime(),new Allow(), eventPublishers: DERP.ApplicationComposition.EventPublisherComposition.Create(new Actor("purchase-test")));
        Assert.That(await stock.OnHand(item.Id,splitBin.Id),Is.EqualTo(2));
        Assert.That(await stock.OnHand(otherItem.Id,otherWarehouse.DefaultBinId),Is.EqualTo(3));
        var invoice = await workflow.PrepareVendorInvoice(Guid.NewGuid(),newOrder.Id,"MULTI",Date,Date);
        Assert.That(invoice.Lines,Has.Count.EqualTo(2));
    }
    [Test]
    public async Task Preview_execution_graphs_history_and_authorization_remain_distinct()
    {
        await EnsureReceiptSchedule();
        var preview = await workflow.ExplainReceiving(order.Id,Date,[new(lineId,warehouse.DefaultBinId,10)]);
        Assert.That(preview.Evaluation.Outcome,Is.EqualTo("received"));
        Assert.That(await Stock.Movements.CountAsync(),Is.Zero);
        Assert.That(await Po.Operations.CountAsync(),Is.EqualTo(5));
        Assert.That(PurchasingAccounting.Operations.All(o => o.Graph is not null && o.Graph.ToMermaid().Contains("flowchart")),Is.True);
        var receipt = await Receive();
        var blocked = await workflow.ExplainReceiving(order.Id,Date,[new(lineId,warehouse.DefaultBinId,1)]);
        Assert.That(blocked.Evaluation.Outcome,Is.EqualTo("blocked"));
        Assert.That(blocked.Evaluation.Steps.Single(s => s.Id == "quantity").State,Is.EqualTo(DecisionState.Failed));
        Assert.That(blocked.Evaluation.Steps.Single(s => s.Id == "accounts").State,Is.EqualTo(DecisionState.NotEvaluated));
        var history = await workflow.OrderHistory(order.Id);
        Assert.That(history.Last().EvidenceJson,Does.Contain("Original item"));
        var inventory = contexts.OfType<InventoryDbContext>().Single(); item.Rename("Renamed item"); await inventory.SaveChangesAsync();
        Assert.That((await workflow.OrderHistory(order.Id)).Last().EvidenceJson,Does.Contain("Original item"));
        Assert.ThrowsAsync<UnauthorizedAccessException>(async () => await Make(new Deny("ReadStock")).OrderLineage(order.Id));
        Assert.ThrowsAsync<UnauthorizedAccessException>(async () => await Make(new Deny("ReceivePurchaseOrder")).ReceivePurchaseOrder(receipt.Id,order.Id,Date,[new(lineId,warehouse.DefaultBinId,10)]));
        var invoice = await Prepare();
        Assert.That(invoice.Lines.Single().Description,Is.EqualTo("Original item"));
        Assert.That((await workflow.ExplainInvoice(invoice.Id,"PostVendorInvoice",Date)).Evaluation.Outcome,Is.EqualTo("posted"));
        Assert.That((await workflow.PayablesHistory(invoice.Id)).Single().EvidenceJson,Does.Contain("Original vendor"));
    }
    [Test]
    public async Task Vendor_eligibility_lifecycle_and_retention_are_enforced()
    {
        var draft = await workflow.CreatePurchaseOrder(Guid.NewGuid(),vendor.Id,Date);
        Assert.ThrowsAsync<OperationBlockedException>(() => workflow.SubmitPurchaseOrder(Guid.NewGuid(),draft.Id));
        await workflow.AddPurchaseOrderLine(Guid.NewGuid(),draft.Id,item.Id,1,2);
        var vendors = contexts.OfType<VendorsDbContext>().Single(); vendor.Deactivate(); await vendors.SaveChangesAsync();
        Assert.ThrowsAsync<OperationBlockedException>(() => workflow.SubmitPurchaseOrder(Guid.NewGuid(),draft.Id));
        Assert.ThrowsAsync<OperationBlockedException>(async () => await workflow.CreatePurchaseOrder(Guid.NewGuid(),vendor.Id,Date));
        await workflow.CancelPurchaseOrder(Guid.NewGuid(),draft.Id,"Not needed");
        // Existing accepted commitments may still receive, invoice and pay inactive vendors.
        await Receive(); var invoice = await Prepare(); await workflow.PostVendorInvoice(Guid.NewGuid(),invoice.Id,Date); await Pay();
        Assert.ThrowsAsync<OperationBlockedException>(async () => await workflow.ChangePurchaseOrderLine(Guid.NewGuid(),order.Id,lineId,1,2));
        Assert.ThrowsAsync<OperationBlockedException>(async () => await workflow.CancelPurchaseOrder(Guid.NewGuid(),order.Id,"Received"));
        var loaded = await Po.PurchaseOrders.Include(o => o.Lines).SingleAsync(o => o.Id == order.Id);
        Po.Remove(loaded);
        Assert.ThrowsAsync<InvalidOperationException>(async () => await Po.SaveChangesAsync());
        Po.ChangeTracker.Clear();
        var receipt = await Po.Receipts.SingleAsync(); Po.Remove(receipt);
        Assert.ThrowsAsync<InvalidOperationException>(async () => await Po.SaveChangesAsync());
        Po.ChangeTracker.Clear();
        var storedInvoice = await Ap.Invoices.SingleAsync(); Ap.Remove(storedInvoice);
        Assert.ThrowsAsync<InvalidOperationException>(async () => await Ap.SaveChangesAsync());
    }
    [Test]
    public async Task Migration_upgrade_retains_legacy_intent_as_draft_and_can_be_reapplied()
    {
        await Ap.GetService<IMigrator>().MigrateAsync("0");
        var initial = Po.Database.GetMigrations().First();
        await Po.GetService<IMigrator>().MigrateAsync(initial);
        await Po.Database.MigrateAsync(); await Ap.Database.MigrateAsync();
        var legacy = await Po.PurchaseOrders.Include(o => o.Lines).SingleAsync();
        Assert.That(legacy.Status,Is.EqualTo(PurchaseOrderStatus.Draft));
        Assert.That(legacy.Id,Is.EqualTo(order.Id));
        Assert.That(legacy.Lines.Single().UnitCost,Is.EqualTo(5));
        Assert.That(await Po.Operations.CountAsync(),Is.Zero);
        // Initial schema predates supplier links: the buyer must complete sourcing before submission.
        await workflow.SetSupplierItem(vendor.Id, item.Id, 0, 5, "LEGACY-SOURCE");
        await workflow.SetVendorFinancialSettings(vendor.Id, "NET30", 1000000,
            (await workflow.GetVendorFinancialSettings(vendor.Id))!.Version);
        await workflow.SubmitAndApprovePurchaseOrder(Guid.NewGuid(),order.Id);
        await Receive();
        Assert.That((await workflow.ReconcileReceiving(Date)).Difference,Is.Zero);
    }
    [Test]
    public async Task One_payment_can_settle_multiple_invoices_without_extra_journals()
    {
        var receipt = await Receive();
        var first = await Prepare(quantities:new Dictionary<Guid,decimal> { [receipt.Lines.Single().Id] = 4 });
        var second = await Prepare("V-002");
        await workflow.PostVendorInvoice(Guid.NewGuid(),first.Id,Date);
        await workflow.PostVendorInvoice(Guid.NewGuid(),second.Id,Date);
        var payment = await Pay(50);
        await workflow.ApplyVendorPayment(Guid.NewGuid(),first.Id,payment.Id,20,Date);
        await workflow.ApplyVendorPayment(Guid.NewGuid(),second.Id,payment.Id,30,Date);
        Assert.That(await Gl.JournalEntries.CountAsync(),Is.EqualTo(4));
        Assert.That((await workflow.Statement(vendor.Id,Date)).Invoices,Is.Empty);
        Assert.That((await workflow.Statement(vendor.Id,Date)).Payments,Is.Empty);
    }
    [Test]
    public async Task Payment_posting_failure_rolls_back_cash_and_payables()
    {
        var payment = await workflow.RecordVendorPayment(Guid.NewGuid(),vendor.Id,Date,20,"Bank");
        await Sql("""
            CREATE FUNCTION payables.fail_payment() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN RAISE EXCEPTION 'Injected payment failure'; END $$;
            CREATE TRIGGER fail_payment BEFORE UPDATE ON payables.payments FOR EACH ROW EXECUTE FUNCTION payables.fail_payment();
            """);
        Assert.ThrowsAsync<DbUpdateException>(async () => await workflow.PostVendorPayment(Guid.NewGuid(),payment.Id,Date));
        Assert.That(await Gl.JournalEntries.CountAsync(),Is.Zero);
        Assert.That((await Ap.Payments.SingleAsync()).Status,Is.EqualTo(DocumentStatus.Draft));
    }
    [Test]
    public async Task Manual_control_account_postings_are_visible_as_reconciliation_differences()
    {
        var journal = new JournalEntry(Date,"Manual control-account posting","test","manual");
        journal.AddPosting(accounts.Cash,3,0); journal.AddPosting(accounts.Payables,0,3);
        journal.Post(Now,"test"); Gl.Add(journal); await Gl.SaveChangesAsync();
        Assert.That((await workflow.Reconcile(Date)).Difference,Is.EqualTo(-3));
    }
    [Test]
    public async Task Invalid_receipt_and_matching_selections_create_no_documents()
    {
        Assert.ThrowsAsync<OperationBlockedException>(async () => await workflow.ReceivePurchaseOrder(Guid.NewGuid(),order.Id,Date,[]));
        Assert.ThrowsAsync<OperationBlockedException>(async () => await Receive(0.00001m));
        Assert.ThrowsAsync<OperationBlockedException>(async () => await workflow.ReceivePurchaseOrder(Guid.NewGuid(),order.Id,Date,[new(Guid.NewGuid(),warehouse.DefaultBinId,1)]));
        Assert.Throws<ArgumentException>(() => workflow.ReceivePurchaseOrder(Guid.NewGuid(),order.Id,Date,[new(lineId,warehouse.DefaultBinId,1),new(lineId,warehouse.DefaultBinId,1)]));
        Assert.That(await Stock.Movements.CountAsync(),Is.Zero);
        await Receive();
        Assert.ThrowsAsync<OperationBlockedException>(async () => await Prepare(quantities:new Dictionary<Guid,decimal> { [Guid.NewGuid()] = 1 }));
        Assert.ThrowsAsync<OperationBlockedException>(async () => await Prepare(quantities:new Dictionary<Guid,decimal>()));
        Assert.That(await Ap.Invoices.CountAsync(),Is.Zero);
    }
    [Test]
    public async Task External_invoice_numbers_and_vendor_application_ownership_are_checked()
    {
        var receipt = await Receive();
        var first = await Prepare(quantities:new Dictionary<Guid,decimal> { [receipt.Lines.Single().Id] = 5 });
        Assert.ThrowsAsync<OperationBlockedException>(async () => await Prepare());
        await workflow.PostVendorInvoice(Guid.NewGuid(),first.Id,Date);
        var vendors = contexts.OfType<VendorsDbContext>().Single(); var other = new Vendor("Other vendor"); vendors.Add(other); await vendors.SaveChangesAsync();
        var payment = await workflow.RecordVendorPayment(Guid.NewGuid(),other.Id,Date,25,"Bank");
        await workflow.PostVendorPayment(Guid.NewGuid(),payment.Id,Date);
        Assert.ThrowsAsync<OperationBlockedException>(async () => await workflow.ApplyVendorPayment(Guid.NewGuid(),first.Id,payment.Id,1,Date));
    }
}
