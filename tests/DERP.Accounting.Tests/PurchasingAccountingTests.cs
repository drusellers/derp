using DERP.Abstractions;
using DERP.GL;
using DERP.Inventory;
using DERP.Warehouse;
using DERP.Migrations;
using DERP.Payables;
using DERP.Purchasing;
using DERP.Stock;
using DERP.Vendors;
using Microsoft.EntityFrameworkCore;
using Npgsql;

using DERP.OrderToCash;
using DERP.ProcureToPay;

namespace DERP.Accounting.Tests;

[NonParallelizable]
public sealed partial class PurchasingAccountingTests
{
    private static readonly DateOnly Date = new(2026,10,20);
    private static readonly DateTimeOffset Now = new(2026,10,20,12,0,0,TimeSpan.Zero);
    private string databaseName = null!;
    private string connectionString = null!;
    private NpgsqlConnection admin = null!;
    private NpgsqlDataSource source = null!;
    private DbContext[] contexts = [];
    private PurchasingAccounting workflow = null!;
    private PurchasingAccounts accounts = null!;
    private Vendor vendor = null!;
    private Item item = null!;
    private WarehouseFacility warehouse = null!;
    private PurchaseOrder order = null!;
    private Guid lineId;
    private PayablesDbContext Ap => contexts.OfType<PayablesDbContext>().Single();
    private PurchasingDbContext Po => contexts.OfType<PurchasingDbContext>().Single();
    private GlDbContext Gl => contexts.OfType<GlDbContext>().Single();
    private StockDbContext Stock => contexts.OfType<StockDbContext>().Single();

    [SetUp]
    public async Task SetUp()
    {
        var settings = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("DERP_MIGRATIONS_TEST_POSTGRES_CONNECTION_STRING") ?? ModuleContexts.DesignTimeConnection);
        settings.Database = "postgres";
        databaseName = "derp_purchasing_test_" + Guid.NewGuid().ToString("N");
        admin = new NpgsqlConnection(settings.ConnectionString); await admin.OpenAsync();
        await using (var cmd = new NpgsqlCommand($"CREATE DATABASE \"{databaseName}\"",admin)) await cmd.ExecuteNonQueryAsync();
        settings.Database = databaseName; connectionString = settings.ConnectionString;
        contexts = ModuleContexts.CreateAll(connectionString);
        foreach (var context in contexts) await context.Database.MigrateAsync();
        source = NpgsqlDataSource.Create(connectionString);
        await DERP.Testing.AccountingPeriodTestSetup.CreateYear(connectionString);
        vendor = new Vendor("Original vendor");
        var vendors = contexts.OfType<VendorsDbContext>().Single(); vendors.Add(vendor); await vendors.SaveChangesAsync();
        item = new Item("Original item", 999m, stockingUnit: "KG");
        var inventory = contexts.OfType<InventoryDbContext>().Single(); inventory.Add(item); await inventory.SaveChangesAsync();
        warehouse = new WarehouseFacility("Main warehouse");
        var warehouses = contexts.OfType<WarehouseDbContext>().Single(); warehouses.Add(warehouse); await warehouses.SaveChangesAsync();
        var inventoryAccount = new Account("1200","Inventory",AccountType.Asset);
        var accrual = new Account("2100","Received not invoiced",AccountType.Liability);
        var ap = new Account("2000","AP",AccountType.Liability);
        var cash = new Account("1000","Cash",AccountType.Asset);
        Gl.AddRange(inventoryAccount,accrual,ap,cash); await Gl.SaveChangesAsync();
        accounts = new(inventoryAccount.Id,accrual.Id,ap.Id,cash.Id);
        workflow = Make();
        var terms = contexts.OfType<DERP.PaymentTerms.PaymentTermsDbContext>().Single();
        var net = new DERP.PaymentTerms.PaymentTerm("NET30", "Net 30", DERP.PaymentTerms.PaymentTermKind.NetDays, 30);
        terms.Add(net); await terms.SaveChangesAsync();
        (await Ap.FinancialSettings.SingleAsync(p => p.Id == vendor.Id)).Change(net.Id, 1000000);
        await Ap.SaveChangesAsync();
        await workflow.SetSupplierItem(vendor.Id, item.Id, 0, 5, "SUP-ITEM");
        order = await workflow.CreatePurchaseOrder(Guid.NewGuid(),vendor.Id,Date);
        await workflow.AddPurchaseOrderLine(Guid.NewGuid(),order.Id,item.Id,10,5);
        lineId = (await workflow.OrderLineage(order.Id)).Lines.Single().OrderLineId;
        var submitted = await workflow.SubmitPurchaseOrder(Guid.NewGuid(), order.Id);
        await workflow.ApprovePurchaseOrder(Guid.NewGuid(), order.Id, submitted.OrderVersion, submitted.Id);
    }
    private PurchasingAccounting Make(IOperationAuthorizer? authorizer = null, string actor = "purchase-test", PurchasingAccounts? configuration = null) =>
        new(source,configuration ?? accounts,new FixedTime(),new Actor(actor),authorizer ?? new Allow(), DERP.ApplicationComposition.EventPublisherComposition.Create(new Actor(actor)));
    private sealed class FixedTime : TimeProvider { public override DateTimeOffset GetUtcNow() => Now; }
    private sealed class Actor(string actor) : ICurrentActor { public string ActorId => actor; }
    private sealed class Allow : IOperationAuthorizer { public Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken cancellationToken = default) => Task.FromResult(true); }
    private sealed class Deny(string verb) : IOperationAuthorizer { public Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken cancellationToken = default) => Task.FromResult(operation != verb); }
    [TearDown]
    public async Task TearDown()
    {
        foreach (var context in contexts) await context.DisposeAsync();
        if (source is not null) await source.DisposeAsync();
        if (admin is not null)
        {
            await using var cmd = new NpgsqlCommand($"DROP DATABASE \"{databaseName}\" WITH (FORCE)",admin); await cmd.ExecuteNonQueryAsync(); await admin.DisposeAsync();
        }
    }
    private readonly SemaphoreSlim receiptScheduleLock = new(1, 1);
    private async Task EnsureReceiptSchedule()
    {
        await receiptScheduleLock.WaitAsync();
        try
        {
            if (!await Po.LineSchedules.AnyAsync(s => s.Id == lineId))
                await workflow.SchedulePurchaseOrderLine(Guid.NewGuid(), order.Id, lineId, warehouse.Id, Date);
        }
        finally { receiptScheduleLock.Release(); }
    }
    private async Task<PurchaseReceipt> Receive(decimal quantity = 10, DateOnly? date = null)
    {
        await EnsureReceiptSchedule();
        return await workflow.ReceivePurchaseOrder(Guid.NewGuid(), order.Id, date ?? Date, [new(lineId, warehouse.DefaultBinId, quantity)]);
    }
    private Task<Invoice> Prepare(string number = "V-001", IReadOnlyDictionary<Guid,decimal>? quantities = null) => workflow.PrepareVendorInvoice(Guid.NewGuid(),order.Id,number,Date,Date.AddDays(30),quantities);
    private async Task<Payment> Pay(decimal amount = 20, DateOnly? date = null)
    {
        var payment = await workflow.RecordVendorPayment(Guid.NewGuid(),vendor.Id,date ?? Date,amount,"Bank transfer");
        await workflow.PostVendorPayment(Guid.NewGuid(),payment.Id,date ?? Date); return payment;
    }

    [Test]
    public async Task Complete_loop_retains_lineage_and_reconciles_both_liabilities()
    {
        Assert.That(await Gl.JournalEntries.CountAsync(),Is.Zero);
        var receipt = await Receive();
        Assert.That(receipt.Number,Is.EqualTo("000001"));
        Assert.That(receipt.Total,Is.EqualTo(50));
        Assert.That(receipt.CreatedBy,Is.EqualTo("purchase-test"));
        Assert.That(receipt.CreatedAt,Is.EqualTo(Now));
        var movement = await Stock.Movements.SingleAsync();
        Assert.That(movement.Id,Is.EqualTo(receipt.Lines.Single().Bins.Single().StockMovementId));
        Assert.That(movement.Quantity,Is.EqualTo(10));
        Assert.That(movement.StockingUnit,Is.EqualTo("KG"));
        Assert.That((await workflow.ReconcileReceiving(Date)).Subledger,Is.EqualTo(50));
        var invoice = await Prepare();
        Assert.That((await workflow.Statement(vendor.Id,Date)).Balance,Is.Zero);
        Assert.That(invoice.Lines.Single().PurchaseReceiptLineId,Is.EqualTo(receipt.Lines.Single().Id));
        await workflow.PostVendorInvoice(Guid.NewGuid(),invoice.Id,Date);
        Assert.That((await workflow.ReconcileReceiving(Date)).Difference,Is.Zero);
        Assert.That((await workflow.ReconcileReceiving(Date)).Subledger,Is.Zero);
        await workflow.ClosePurchaseOrder(Guid.NewGuid(),order.Id); // Settlement is independent.
        var payment = await Pay();
        var before = await workflow.Statement(vendor.Id,Date);
        Assert.That(before.Invoices.Single().Remaining,Is.EqualTo(50));
        Assert.That(before.Payments.Single().Remaining,Is.EqualTo(20));
        var app = Guid.NewGuid();
        await workflow.ApplyVendorPayment(app,invoice.Id,payment.Id,20,Date);
        await workflow.ApplyVendorPayment(app,invoice.Id,payment.Id,20,Date);
        Assert.That(await Gl.JournalEntries.CountAsync(),Is.EqualTo(3));
        var reconciliation = await workflow.Reconcile(Date);
        Assert.That(reconciliation.Subledger,Is.EqualTo(30));
        Assert.That(reconciliation.Difference,Is.Zero);
        var flow = await workflow.OrderLineage(order.Id);
        Assert.That(flow.Lifecycle,Is.EqualTo(PurchaseOrderStatus.Closed));
        Assert.That(flow.Receiving,Is.EqualTo("FullyReceived"));
        Assert.That(flow.Billing,Is.EqualTo("FullyInvoiced"));
        Assert.That(flow.Settlement,Is.EqualTo("PartiallySettled"));
        Assert.That(flow.Invoices.Single().Applications.Single().PaymentId,Is.EqualTo(payment.Id));
        var final = await Pay(30);
        await workflow.ApplyVendorPayment(Guid.NewGuid(),invoice.Id,final.Id,30,Date);
        Assert.That((await workflow.Statement(vendor.Id,Date)).Balance,Is.Zero);
        Assert.That((await workflow.Reconcile(Date)).Difference,Is.Zero);
        Assert.That((await workflow.OrderLineage(order.Id)).Settlement,Is.EqualTo("Settled"));
        var journals = await Gl.JournalEntries.Include(j => j.Postings).ToListAsync();
        var receiptJournal = journals.Single(j => j.Id == receipt.JournalEntryId);
        Assert.That(receiptJournal.Postings.Single(p => p.AccountId == accounts.Inventory).Debit,Is.EqualTo(50));
        Assert.That(receiptJournal.Postings.Single(p => p.AccountId == accounts.ReceivedNotInvoiced).Credit,Is.EqualTo(50));
        Assert.That(journals.All(j => j.Postings.Sum(p => p.Debit) == j.Postings.Sum(p => p.Credit)),Is.True);
    }

    [Test]
    public async Task Partial_receiving_and_draft_matching_prevent_over_receipt_and_over_invoice()
    {
        var receipt = await Receive(4);
        Assert.ThrowsAsync<OperationBlockedException>(async () => await Receive(7));
        var line = receipt.Lines.Single();
        var first = await Prepare(quantities:new Dictionary<Guid,decimal> { [line.Id] = 1.5m });
        Assert.That(first.Total,Is.EqualTo(7.5m));
        var second = await Prepare("V-002");
        Assert.That(second.Total,Is.EqualTo(12.5m));
        Assert.ThrowsAsync<OperationBlockedException>(async () => await Prepare("V-003"));
        Assert.ThrowsAsync<OperationBlockedException>(async () => await workflow.ClosePurchaseOrder(Guid.NewGuid(),order.Id));
        await workflow.CancelDraftVendorInvoice(Guid.NewGuid(),first.Id,"Wrong invoice");
        var replacement = await Prepare("V-001"); // Cancelled number may be reused.
        Assert.That(replacement.Total,Is.EqualTo(first.Total));
        await workflow.PostVendorInvoice(Guid.NewGuid(),second.Id,Date);
        await workflow.PostVendorInvoice(Guid.NewGuid(),replacement.Id,Date);
        await Receive(6);
        var last = await Prepare("V-003"); await workflow.PostVendorInvoice(Guid.NewGuid(),last.Id,Date);
        await workflow.ClosePurchaseOrder(Guid.NewGuid(),order.Id);
        Assert.That((await workflow.ReconcileReceiving(Date)).Difference,Is.Zero);
        Assert.ThrowsAsync<OperationBlockedException>(async () => await workflow.CancelDraftVendorInvoice(Guid.NewGuid(),last.Id,"No"));
        Assert.ThrowsAsync<OperationBlockedException>(async () => await workflow.CancelPurchaseOrder(Guid.NewGuid(),order.Id,"No"));
    }

    [Test]
    public async Task Replays_are_actor_and_request_bound_including_null_remaining_selections()
    {
        await EnsureReceiptSchedule();
        var receiptId = Guid.NewGuid();
        var receipt = await workflow.ReceivePurchaseOrder(receiptId,order.Id,Date,[new(lineId,warehouse.DefaultBinId,4)]);
        var replay = await workflow.ReceivePurchaseOrder(receiptId,order.Id,Date,[new(lineId,warehouse.DefaultBinId,4.0000m)]);
        Assert.That(replay.Id,Is.EqualTo(receipt.Id));
        Assert.ThrowsAsync<InvalidOperationException>(async () => await workflow.ReceivePurchaseOrder(receiptId,order.Id,Date,[new(lineId,warehouse.DefaultBinId,5)]));
        Assert.ThrowsAsync<InvalidOperationException>(async () => await Make(actor:"another").ReceivePurchaseOrder(receiptId,order.Id,Date,[new(lineId,warehouse.DefaultBinId,4)]));
        Assert.ThrowsAsync<UnauthorizedAccessException>(async () => await Make(new Deny("Receipt")).ReceivePurchaseOrder(receiptId,order.Id,Date,[new(lineId,warehouse.DefaultBinId,4)]));
        var invoiceId = Guid.NewGuid();
        var invoice = await workflow.PrepareVendorInvoice(invoiceId,order.Id,"V-001",Date,Date);
        await Receive(6);
        var invoiceReplay = await workflow.PrepareVendorInvoice(invoiceId,order.Id,"V-001",Date,Date);
        Assert.That(invoiceReplay.Total,Is.EqualTo(20));
        Assert.ThrowsAsync<InvalidOperationException>(async () => await workflow.PrepareVendorInvoice(invoiceId,order.Id,"V-001",Date,Date,new Dictionary<Guid,decimal> { [receipt.Lines.Single().Id] = 4 }));
        var postId = Guid.NewGuid();
        var journalId = await workflow.PostVendorInvoice(postId,invoiceId,Date);
        Assert.That(await workflow.PostVendorInvoice(postId,invoiceId,Date),Is.EqualTo(journalId));
        Assert.ThrowsAsync<InvalidOperationException>(async () => await workflow.PostVendorInvoice(postId,invoiceId,Date.AddDays(1)));
        Assert.ThrowsAsync<InvalidOperationException>(async () => await Make(actor:"another").PostVendorInvoice(postId,invoiceId,Date));
        Assert.That(await Gl.JournalEntries.CountAsync(),Is.EqualTo(3));
    }

    [Test]
    public async Task As_of_reports_use_accounting_and_application_dates()
    {
        var receipt = await Receive(date:Date.AddDays(1));
        var invoice = await Prepare(); await workflow.PostVendorInvoice(Guid.NewGuid(),invoice.Id,Date.AddDays(2));
        var payment = await Pay(20,Date.AddDays(3));
        await workflow.ApplyVendorPayment(Guid.NewGuid(),invoice.Id,payment.Id,20,Date.AddDays(4));
        Assert.That((await workflow.ReconcileReceiving(Date)).Subledger,Is.Zero);
        Assert.That((await workflow.ReconcileReceiving(Date.AddDays(1))).Subledger,Is.EqualTo(50));
        Assert.That((await workflow.ReconcileReceiving(Date.AddDays(2))).Subledger,Is.Zero);
        Assert.That((await workflow.Statement(vendor.Id,Date.AddDays(2))).Balance,Is.EqualTo(50));
        var unapplied = await workflow.Statement(vendor.Id,Date.AddDays(3));
        Assert.That(unapplied.Invoices.Single().Remaining,Is.EqualTo(50));
        Assert.That(unapplied.Payments.Single().Remaining,Is.EqualTo(20));
        Assert.That((await workflow.Statement(vendor.Id,Date.AddDays(4))).Invoices.Single().Remaining,Is.EqualTo(30));
        foreach (var days in Enumerable.Range(0,5))
        {
            Assert.That((await workflow.Reconcile(Date.AddDays(days))).Difference,Is.Zero);
            Assert.That((await workflow.ReconcileReceiving(Date.AddDays(days))).Difference,Is.Zero);
        }
    }

    [Test]
    public async Task Dates_inactive_destinations_bad_accounts_and_unreceived_lines_are_blocked()
    {
        Assert.ThrowsAsync<OperationBlockedException>(async () => await Prepare());
        Assert.ThrowsAsync<OperationBlockedException>(async () => await Receive(date:Date.AddDays(-1)));
        var warehouses = contexts.OfType<WarehouseDbContext>().Single(); warehouse.Deactivate(); await warehouses.SaveChangesAsync();
        Assert.ThrowsAsync<OperationBlockedException>(async () => await Receive());
        warehouse.Activate(); await warehouses.SaveChangesAsync();
        var invalid = Make(configuration:accounts with { Inventory = accounts.Cash });
        Assert.ThrowsAsync<OperationBlockedException>(async () => await invalid.ReceivePurchaseOrder(Guid.NewGuid(),order.Id,Date,[new(lineId,warehouse.DefaultBinId,1)]));
        Assert.That(await Stock.Movements.CountAsync(),Is.Zero);
        await Receive(date:Date.AddDays(1));
        var invoice = await Prepare();
        Assert.ThrowsAsync<OperationBlockedException>(async () => await workflow.PostVendorInvoice(Guid.NewGuid(),invoice.Id,Date));
        await workflow.PostVendorInvoice(Guid.NewGuid(),invoice.Id,Date.AddDays(1));
        var payment = await Pay();
        Assert.ThrowsAsync<OperationBlockedException>(async () => await workflow.ApplyVendorPayment(Guid.NewGuid(),invoice.Id,payment.Id,1,Date));
    }
}
