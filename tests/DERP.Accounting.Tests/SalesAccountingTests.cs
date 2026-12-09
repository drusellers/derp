using DERP.Abstractions;
using DERP.Customers;
using DERP.GL;
using DERP.Inventory;
using DERP.Migrations;
using DERP.Receivables;
using DERP.Sales;
using Microsoft.EntityFrameworkCore;
using Npgsql;

using DERP.OrderToCash;
using DERP.ProcureToPay;

namespace DERP.Accounting.Tests;

[NonParallelizable]
public sealed partial class SalesAccountingTests
{
    private static readonly DateOnly Date = new(2026, 10, 20);
    private static readonly DateTimeOffset Now = new(2026, 10, 20, 12, 0, 0, TimeSpan.Zero);
    private string databaseName = null!;
    private string connectionString = null!;
    private NpgsqlConnection admin = null!;
    private NpgsqlDataSource source = null!;
    private DbContext[] contexts = null!;
    private SalesAccounting workflow = null!;
    private AccountingAccounts accounts = null!;
    private Customer customer = null!;
    private Item item = null!;
    private SalesOrder order = null!;
    private SalesOrderLine line = null!;
    private ReceivablesDbContext Rm => contexts.OfType<ReceivablesDbContext>().Single();
    private GlDbContext Gl => contexts.OfType<GlDbContext>().Single();

    [SetUp]
    public async Task SetUp()
    {
        var settings = new NpgsqlConnectionStringBuilder(
            Environment.GetEnvironmentVariable("DERP_MIGRATIONS_TEST_POSTGRES_CONNECTION_STRING") ?? ModuleContexts.DesignTimeConnection);
        databaseName = "derp_accounting_test_" + Guid.NewGuid().ToString("N");
        settings.Database = "postgres";
        admin = new NpgsqlConnection(settings.ConnectionString);
        await admin.OpenAsync();
        await using (var create = new NpgsqlCommand($"CREATE DATABASE \"{databaseName}\"", admin))
            await create.ExecuteNonQueryAsync();
        settings.Database = databaseName;
        connectionString = settings.ConnectionString;
        contexts = ModuleContexts.CreateAll(connectionString);
        foreach (var context in contexts) await context.Database.MigrateAsync();
        source = NpgsqlDataSource.Create(connectionString);
        await DERP.Testing.AccountingPeriodTestSetup.CreateYear(connectionString);
        var customers = contexts.OfType<CustomersDbContext>().Single();
        customer = new Customer("Original customer");
        customers.Add(customer);
        await customers.SaveChangesAsync();
        var terms = contexts.OfType<DERP.PaymentTerms.PaymentTermsDbContext>().Single();
        var net = new DERP.PaymentTerms.PaymentTerm("NET30", "Net 30", DERP.PaymentTerms.PaymentTermKind.NetDays, 30);
        terms.Add(net); await terms.SaveChangesAsync();
        (await Rm.FinancialSettings.SingleAsync(p => p.Id == customer.Id)).Change(net.Id, 1000000);
        await Rm.SaveChangesAsync();
        var inventory = contexts.OfType<InventoryDbContext>().Single();
        item = new Item("Consulting", 50);
        inventory.Add(item);
        await inventory.SaveChangesAsync();
        order = new SalesOrder(customer.Id, Date);
        line = order.AddLine(item.Id, 2, 50);
        var sales = contexts.OfType<SalesDbContext>().Single();
        sales.Add(order);
        await sales.SaveChangesAsync();
        var ar = new Account("1100", "AR", AccountType.Asset);
        var cash = new Account("1000", "Cash", AccountType.Asset);
        var revenue = new Account("4000", "Revenue", AccountType.Revenue);
        Gl.AddRange(ar, cash, revenue);
        await Gl.SaveChangesAsync();
        accounts = new AccountingAccounts(ar.Id, revenue.Id, cash.Id);
        workflow = new SalesAccounting(source, accounts, new FixedTime(), new Actor(), new AllowOperations(), eventPublishers: DERP.ApplicationComposition.EventPublisherComposition.Create(new Actor()));
        var submitted = await workflow.SubmitOrder(Guid.NewGuid(), order.Id);
        await workflow.ApproveOrder(Guid.NewGuid(), order.Id, submitted.OrderVersion, submitted.Id);
    }

    [TearDown]
    public async Task TearDown()
    {
        foreach (var context in contexts ?? []) await context.DisposeAsync();
        if (source is not null) await source.DisposeAsync();
        if (admin is not null)
        {
            await using var drop = new NpgsqlCommand($"DROP DATABASE \"{databaseName}\" WITH (FORCE)", admin);
            await drop.ExecuteNonQueryAsync();
            await admin.DisposeAsync();
        }
    }

    private Task<Invoice> Prepare() => workflow.PrepareInvoice(Guid.NewGuid(), order.Id, Date, Date.AddDays(30));
    private async Task<Receipt> Pay(decimal amount = 40)
    {
        var receipt = await workflow.CreateReceipt(Guid.NewGuid(), customer.Id, Date, amount, "Bank transfer");
        await workflow.PostReceipt(receipt.Id, Date);
        return receipt;
    }

    [Test]
    public async Task Complete_loop_preserves_sources_and_reconciles_partial_and_full_settlement()
    {
        Assert.That(await Gl.JournalEntries.CountAsync(), Is.Zero, "An order has no accounting effect.");
        var invoice = await Prepare();
        Assert.That((await workflow.Statement(customer.Id, Date)).Balance, Is.Zero, "Drafts create no debt.");
        var journalId = await workflow.PostInvoice(invoice.Id, Date);
        Assert.That(await workflow.PostInvoice(invoice.Id, Date), Is.EqualTo(journalId));
        var receipt = await Pay();
        var reconciliation = await workflow.Reconcile(Date);
        Assert.Multiple(() =>
        {
            Assert.That(reconciliation.Subledger, Is.EqualTo(60));
            Assert.That(reconciliation.GeneralLedger, Is.EqualTo(60));
            Assert.That(reconciliation.Difference, Is.Zero);
        });
        var beforeApplication = await workflow.Statement(customer.Id, Date);
        Assert.That(beforeApplication.Invoices.Single().Remaining, Is.EqualTo(100));
        Assert.That(beforeApplication.Receipts.Single().Remaining, Is.EqualTo(40));
        var appId = Guid.NewGuid();
        await workflow.ApplyReceipt(appId, invoice.Id, receipt.Id, 40, Date);
        await workflow.ApplyReceipt(appId, invoice.Id, receipt.Id, 40, Date);
        var statement = await workflow.Statement(customer.Id, Date);
        Assert.Multiple(() =>
        {
            Assert.That(statement.Invoices.Single().Remaining, Is.EqualTo(60));
            Assert.That(statement.Receipts, Is.Empty);
            Assert.That(statement.Balance, Is.EqualTo(60));
        });
        Assert.That(await Gl.JournalEntries.CountAsync(), Is.EqualTo(2), "Applying cash creates no GL entry.");
        var finalPayment = await Pay(60);
        await workflow.ApplyReceipt(Guid.NewGuid(), invoice.Id, finalPayment.Id, 60, Date);
        Assert.That((await workflow.Statement(customer.Id, Date)).Invoices, Is.Empty);
        Assert.That((await workflow.Reconcile(Date)).GeneralLedger, Is.Zero);
        var stored = await Rm.Invoices.Include(i => i.Lines).SingleAsync();
        var journal = await Gl.JournalEntries.Include(j => j.Postings).SingleAsync(j => j.Id == journalId);
        Assert.Multiple(() =>
        {
            Assert.That(stored.Status, Is.EqualTo(DocumentStatus.Posted));
            Assert.That(stored.SalesOrderId, Is.EqualTo(order.Id));
            Assert.That(stored.Lines.Single().SalesOrderLineId, Is.EqualTo(line.Id));
            Assert.That(stored.PostedBy, Is.EqualTo("accounting-test"));
            Assert.That(stored.PostedAt, Is.EqualTo(Now));
            Assert.That(stored.CreatedAt, Is.EqualTo(Now));
            Assert.That(stored.CreatedBy, Is.EqualTo("accounting-test"));
            Assert.That(journal.SourceDocumentId, Is.EqualTo(stored.Id.ToString()));
            Assert.That(journal.Postings.Single(p => p.AccountId == accounts.Receivables).Debit, Is.EqualTo(100));
            Assert.That(journal.Postings.Single(p => p.AccountId == accounts.Revenue).Credit, Is.EqualTo(100));
        });
    }

    [Test]
    public async Task Split_invoices_reserve_quantities_and_snapshot_names_and_prices()
    {
        var firstId = Guid.NewGuid();
        var selection = new Dictionary<Guid, decimal> { [line.Id] = 0.5m };
        var first = await workflow.PrepareInvoice(firstId, order.Id, Date, Date, selection);
        var inventory = contexts.OfType<InventoryDbContext>().Single();
        item.Rename("Renamed consulting");
        item.ChangeStandardPrice(500);
        await inventory.SaveChangesAsync();
        var customers = contexts.OfType<CustomersDbContext>().Single();
        customer.Rename("Renamed customer");
        customer.Deactivate();
        await customers.SaveChangesAsync();
        var second = await Prepare();
        Assert.Multiple(() =>
        {
            Assert.That(first.Total, Is.EqualTo(25));
            Assert.That(first.CustomerName, Is.EqualTo("Original customer"));
            Assert.That(first.Lines.Single().Description, Is.EqualTo("Consulting"));
            Assert.That(second.Total, Is.EqualTo(75));
            Assert.That(second.CustomerName, Is.EqualTo("Renamed customer"));
            Assert.That(second.Lines.Single().UnitPrice, Is.EqualTo(50));
        });
        Assert.That((await workflow.PrepareInvoice(firstId, order.Id, Date, Date, selection)).Id, Is.EqualTo(firstId));
        Assert.CatchAsync<InvalidOperationException>(async () => await Prepare());
        await workflow.PostInvoice(first.Id, Date);
        await workflow.PostInvoice(second.Id, Date);
        Assert.That((await workflow.Reconcile(Date)).Subledger, Is.EqualTo(100));
    }

    [Test]
    public async Task Overbilling_and_unknown_lines_are_rejected()
    {
        Assert.CatchAsync<InvalidOperationException>(async () => await workflow.PrepareInvoice(Guid.NewGuid(), order.Id, Date, Date,
            new Dictionary<Guid, decimal> { [line.Id] = 3 }));
        Assert.CatchAsync<InvalidOperationException>(async () => await workflow.PrepareInvoice(Guid.NewGuid(), order.Id, Date, Date,
            new Dictionary<Guid, decimal> { [Guid.NewGuid()] = 1 }));
        Assert.That(await Rm.Invoices.CountAsync(), Is.Zero);
    }

    [Test]
    public async Task Posting_is_atomic_even_when_receivables_save_fails_after_gl_save()
    {
        var invoice = await Prepare();
        await Rm.Database.ExecuteSqlRawAsync("""
            CREATE FUNCTION receivables.reject_post() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN RAISE EXCEPTION 'test failure after GL save'; END $$;
            CREATE TRIGGER reject_post BEFORE UPDATE ON receivables.invoices
            FOR EACH ROW EXECUTE FUNCTION receivables.reject_post();
            """);
        Assert.ThrowsAsync<DbUpdateException>(async () => await workflow.PostInvoice(invoice.Id, Date));
        Assert.That(await Gl.JournalEntries.CountAsync(), Is.Zero);
        Assert.That((await Rm.Invoices.AsNoTracking().SingleAsync()).Status, Is.EqualTo(DocumentStatus.Draft));
        await Rm.Database.ExecuteSqlRawAsync("DROP TRIGGER reject_post ON receivables.invoices; DROP FUNCTION receivables.reject_post();");
        await workflow.PostInvoice(invoice.Id, Date);
        Assert.That(await Gl.JournalEntries.CountAsync(), Is.EqualTo(1));
    }

    [Test]
    public async Task Invalid_gl_configuration_leaves_invoice_and_receipt_unposted()
    {
        var invoice = await Prepare();
        var receipt = await workflow.CreateReceipt(Guid.NewGuid(), customer.Id, Date, 40, "Bank");
        (await Gl.Accounts.SingleAsync(a => a.Id == accounts.Revenue)).Deactivate();
        await Gl.SaveChangesAsync();
        Assert.CatchAsync<InvalidOperationException>(async () => await workflow.PostInvoice(invoice.Id, Date));
        Assert.CatchAsync<InvalidOperationException>(async () => await workflow.PostReceipt(receipt.Id, Date));
        Assert.That(await Gl.JournalEntries.CountAsync(), Is.Zero);
        Assert.That((await Rm.Invoices.SingleAsync()).Status, Is.EqualTo(DocumentStatus.Draft));
        Assert.That((await Rm.Receipts.SingleAsync()).Status, Is.EqualTo(DocumentStatus.Draft));
    }

    [Test]
    public async Task Applications_reject_unposted_cross_customer_overapplied_and_early_documents()
    {
        var invoice = await Prepare();
        var receipt = await workflow.CreateReceipt(Guid.NewGuid(), customer.Id, Date, 40, "Bank");
        Assert.CatchAsync<InvalidOperationException>(async () => await workflow.ApplyReceipt(Guid.NewGuid(), invoice.Id, receipt.Id, 1, Date));
        await workflow.PostInvoice(invoice.Id, Date);
        Assert.CatchAsync<InvalidOperationException>(async () => await workflow.ApplyReceipt(Guid.NewGuid(), invoice.Id, receipt.Id, 1, Date));
        await workflow.PostReceipt(receipt.Id, Date);
        Assert.CatchAsync<InvalidOperationException>(async () => await workflow.ApplyReceipt(Guid.NewGuid(), invoice.Id, receipt.Id, 41, Date));
        Assert.CatchAsync<InvalidOperationException>(async () => await workflow.ApplyReceipt(Guid.NewGuid(), invoice.Id, receipt.Id, 1, Date.AddDays(-1)));
        var otherCustomer = new Customer("Other customer");
        var customers = contexts.OfType<CustomersDbContext>().Single();
        customers.Add(otherCustomer);
        await customers.SaveChangesAsync();
        var otherReceipt = await workflow.CreateReceipt(Guid.NewGuid(), otherCustomer.Id, Date, 200, "Other bank");
        await workflow.PostReceipt(otherReceipt.Id, Date);
        Assert.CatchAsync<InvalidOperationException>(async () => await workflow.ApplyReceipt(Guid.NewGuid(), invoice.Id, otherReceipt.Id, 1, Date));
        var largeReceipt = await Pay(200);
        Assert.CatchAsync<InvalidOperationException>(async () => await workflow.ApplyReceipt(Guid.NewGuid(), invoice.Id, largeReceipt.Id, 101, Date));
        Assert.That(await Rm.Applications.CountAsync(), Is.Zero);
    }

    [Test]
    public async Task As_of_balances_use_accounting_and_application_dates_not_creation_time()
    {
        var invoice = await Prepare();
        await workflow.PostInvoice(invoice.Id, Date.AddDays(1));
        var receipt = await workflow.CreateReceipt(Guid.NewGuid(), customer.Id, Date, 40, "Bank");
        await workflow.PostReceipt(receipt.Id, Date.AddDays(2));
        await workflow.ApplyReceipt(Guid.NewGuid(), invoice.Id, receipt.Id, 40, Date.AddDays(3));
        Assert.That((await workflow.Statement(customer.Id, Date)).Balance, Is.Zero);
        Assert.That((await workflow.Statement(customer.Id, Date.AddDays(1))).Balance, Is.EqualTo(100));
        var unapplied = await workflow.Statement(customer.Id, Date.AddDays(2));
        Assert.That(unapplied.Invoices.Single().Remaining, Is.EqualTo(100));
        Assert.That(unapplied.Receipts.Single().Remaining, Is.EqualTo(40));
        Assert.That((await workflow.Statement(customer.Id, Date.AddDays(3))).Invoices.Single().Remaining, Is.EqualTo(60));
        foreach (var offset in Enumerable.Range(0, 4))
            Assert.That((await workflow.Reconcile(Date.AddDays(offset))).Difference, Is.Zero);
    }

    [Test]
    public async Task Reusing_operation_ids_with_changed_arguments_is_rejected()
    {
        var invoice = await Prepare();
        Assert.CatchAsync<InvalidOperationException>(async () => await workflow.PrepareInvoice(invoice.Id, order.Id, Date, Date));
        await workflow.PostInvoice(invoice.Id, Date);
        Assert.CatchAsync<InvalidOperationException>(async () => await workflow.PostInvoice(invoice.Id, Date.AddDays(1)));
        var receipt = await Pay();
        Assert.CatchAsync<InvalidOperationException>(async () => await workflow.CreateReceipt(receipt.Id, customer.Id, Date, 50, "Bank transfer"));
        await workflow.ApplyReceipt(Guid.Parse("00000000-0000-0000-0000-000000000001"), invoice.Id, receipt.Id, 10, Date);
        Assert.CatchAsync<InvalidOperationException>(async () => await workflow.ApplyReceipt(Guid.Parse("00000000-0000-0000-0000-000000000001"), invoice.Id, receipt.Id, 11, Date));
    }

    [Test]
    public async Task Posted_documents_and_applications_cannot_be_edited_or_deleted_through_savechanges()
    {
        var invoice = await Prepare();
        await workflow.PostInvoice(invoice.Id, Date);
        var receipt = await Pay();
        await workflow.ApplyReceipt(Guid.NewGuid(), invoice.Id, receipt.Id, 40, Date);
        var stored = await Rm.Invoices.SingleAsync();
        Rm.Entry(stored).Property(i => i.CustomerName).CurrentValue = "Tampered";
        Assert.CatchAsync<InvalidOperationException>(async () => await Rm.SaveChangesAsync());
        Rm.ChangeTracker.Clear();
        Rm.Remove(await Rm.Receipts.SingleAsync());
        Assert.CatchAsync<InvalidOperationException>(async () => await Rm.SaveChangesAsync());
        Rm.ChangeTracker.Clear();
        Rm.Entry(await Rm.InvoiceLines.SingleAsync()).Property(l => l.UnitPrice).CurrentValue = 99;
        Assert.CatchAsync<InvalidOperationException>(async () => await Rm.SaveChangesAsync());
        Rm.ChangeTracker.Clear();
        Rm.Entry(await Rm.Applications.SingleAsync()).Property(a => a.Amount).CurrentValue = 1;
        Assert.CatchAsync<InvalidOperationException>(async () => await Rm.SaveChangesAsync());
    }

    private static async Task<Exception?> Capture(Func<Task> operation)
    {
        try { await operation(); return null; }
        catch (Exception ex) { return ex; }
    }

    [Test]
    public async Task Concurrent_applications_cannot_overdraw_invoice_or_receipt()
    {
        var invoice = await Prepare();
        await workflow.PostInvoice(invoice.Id, Date);
        var receipt = await Pay(100);
        var results = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => Capture(async () =>
            await workflow.ApplyReceipt(Guid.NewGuid(), invoice.Id, receipt.Id, 60, Date))));
        Assert.That(results.Count(e => e is null), Is.EqualTo(1));
        Assert.That(results.Single(e => e is not null), Is.InstanceOf<InvalidOperationException>());
        Assert.That(await Rm.Applications.SumAsync(a => a.Amount), Is.EqualTo(60));
    }

    [Test]
    public async Task Concurrent_preparation_and_posting_do_not_duplicate_billing_or_journals()
    {
        var results = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => Capture(async () => await Prepare())));
        Assert.That(results.Count(e => e is null), Is.EqualTo(1));
        Assert.That(results.Single(e => e is not null), Is.InstanceOf<InvalidOperationException>());
        var invoice = await Rm.Invoices.SingleAsync();
        var journals = await Task.WhenAll(workflow.PostInvoice(invoice.Id, Date), workflow.PostInvoice(invoice.Id, Date));
        Assert.That(journals[0], Is.EqualTo(journals[1]));
        Assert.That(await Gl.JournalEntries.CountAsync(), Is.EqualTo(1));
    }

    [Test]
    public async Task Concurrent_applications_to_different_invoices_cannot_overdraw_one_receipt()
    {
        var first = await workflow.PrepareInvoice(Guid.NewGuid(), order.Id, Date, Date,
            new Dictionary<Guid, decimal> { [line.Id] = 1 });
        var second = await Prepare();
        await workflow.PostInvoice(first.Id, Date);
        await workflow.PostInvoice(second.Id, Date);
        var receipt = await Pay(60);
        var results = await Task.WhenAll(new[] { first, second }.Select(invoice => Capture(async () =>
            await workflow.ApplyReceipt(Guid.NewGuid(), invoice.Id, receipt.Id, 40, Date))));
        Assert.That(results.Count(e => e is null), Is.EqualTo(1));
        Assert.That(results.Single(e => e is not null), Is.InstanceOf<InvalidOperationException>());
        Assert.That(await Rm.Applications.SumAsync(a => a.Amount), Is.EqualTo(40));
    }

    [Test]
    public async Task Concurrent_applications_from_different_receipts_cannot_overpay_one_invoice()
    {
        var invoice = await Prepare();
        await workflow.PostInvoice(invoice.Id, Date);
        var first = await Pay(100);
        var second = await Pay(100);
        var results = await Task.WhenAll(new[] { first, second }.Select(receipt => Capture(async () =>
            await workflow.ApplyReceipt(Guid.NewGuid(), invoice.Id, receipt.Id, 60, Date))));
        Assert.That(results.Count(e => e is null), Is.EqualTo(1));
        Assert.That(results.Single(e => e is not null), Is.InstanceOf<InvalidOperationException>());
        Assert.That(await Rm.Applications.SumAsync(a => a.Amount), Is.EqualTo(60));
    }

    [Test]
    public async Task Concurrent_retries_with_same_ids_return_existing_documents_and_application()
    {
        var invoiceId = Guid.NewGuid();
        var invoices = await Task.WhenAll(
            workflow.PrepareInvoice(invoiceId, order.Id, Date, Date),
            workflow.PrepareInvoice(invoiceId, order.Id, Date, Date));
        Assert.That(invoices.Select(i => i.Id), Is.All.EqualTo(invoiceId));
        await workflow.PostInvoice(invoiceId, Date);
        var receiptId = Guid.NewGuid();
        await Task.WhenAll(
            workflow.CreateReceipt(receiptId, customer.Id, Date, 40, "Bank"),
            workflow.CreateReceipt(receiptId, customer.Id, Date, 40, "Bank"));
        var journals = await Task.WhenAll(workflow.PostReceipt(receiptId, Date), workflow.PostReceipt(receiptId, Date));
        Assert.That(journals[0], Is.EqualTo(journals[1]));
        var applicationId = Guid.NewGuid();
        await Task.WhenAll(
            workflow.ApplyReceipt(applicationId, invoiceId, receiptId, 40, Date),
            workflow.ApplyReceipt(applicationId, invoiceId, receiptId, 40, Date));
        Assert.That(await Rm.Invoices.CountAsync(), Is.EqualTo(1));
        Assert.That(await Rm.Receipts.CountAsync(), Is.EqualTo(1));
        Assert.That(await Rm.Applications.CountAsync(), Is.EqualTo(1));
        Assert.That(await Gl.JournalEntries.CountAsync(), Is.EqualTo(2));
    }

    [Test]
    public async Task Reconciliation_exposes_manual_control_account_postings()
    {
        var journal = new JournalEntry(Date, "Manual AR adjustment");
        journal.AddPosting(accounts.Receivables, 10, 0);
        journal.AddPosting(accounts.Revenue, 0, 10);
        journal.Post(Now, "tester");
        Gl.Add(journal);
        await Gl.SaveChangesAsync();
        var reconciliation = await workflow.Reconcile(Date);
        Assert.That(reconciliation.Subledger, Is.Zero);
        Assert.That(reconciliation.GeneralLedger, Is.EqualTo(10));
        Assert.That(reconciliation.Difference, Is.EqualTo(-10));
    }

    [Test]
    public async Task Database_constraints_protect_amounts_posting_metadata_and_source_documents()
    {
        var invoice = await Prepare();
        var receipt = await Pay();
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        async Task Reject(string sql, string expectedState)
        {
            await using var command = new NpgsqlCommand(sql, connection);
            var exception = Assert.ThrowsAsync<PostgresException>(async () => await command.ExecuteNonQueryAsync());
            Assert.That(exception!.SqlState, Is.EqualTo(expectedState));
        }
        await Reject($"UPDATE receivables.invoices SET status = 1 WHERE id = '{invoice.Id}'", PostgresErrorCodes.CheckViolation);
        await Reject($"UPDATE receivables.invoices SET total = 'NaN' WHERE id = '{invoice.Id}'", PostgresErrorCodes.CheckViolation);
        await Reject($"UPDATE receivables.invoice_lines SET amount = 1 WHERE invoice_id = '{invoice.Id}'", PostgresErrorCodes.CheckViolation);
        await Reject($"UPDATE receivables.receipts SET amount = -1 WHERE id = '{receipt.Id}'", PostgresErrorCodes.CheckViolation);
        await Reject($"DELETE FROM sales.sales_orders WHERE id = '{order.Id}'", PostgresErrorCodes.RestrictViolation);
        await Reject($"DELETE FROM sales.sales_order_lines WHERE id = '{line.Id}'", PostgresErrorCodes.RestrictViolation);
        await Reject($"DELETE FROM gl.journal_entries WHERE id = '{(await Rm.Receipts.SingleAsync()).JournalEntryId}'", PostgresErrorCodes.RestrictViolation);
    }

    private sealed class AllowOperations : IOperationAuthorizer
    {
        public Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken cancellationToken = default) => Task.FromResult(true);
    }

    private sealed class Actor : ICurrentActor { public string ActorId => "accounting-test"; }
    private sealed class FixedTime : TimeProvider { public override DateTimeOffset GetUtcNow() => Now; }
}
