using DERP.Abstractions;
using DERP.GL;
using DERP.Payables;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace DERP.Accounting.Tests;

public sealed partial class PurchasingAccountingTests
{
    private async Task<Account> BillExpense()
    {
        var expense = new Account("6000", "Internet expense", AccountType.Expense);
        Gl.Add(expense); await Gl.SaveChangesAsync(); return expense;
    }

    [Test]
    public async Task Expense_bill_draft_post_partial_payment_and_application_share_AP_without_receipts()
    {
        var expense = await BillExpense();
        var service = Make(configuration: new(Guid.Empty, Guid.Empty, accounts.Payables, accounts.Cash));
        var id = Guid.NewGuid();
        var bill = await service.PrepareExpenseBill(id, vendor.Id, " INTERNET-001 ", Date, [new(expense.Id, "Internet service", 100)]);
        Assert.That(bill.Kind, Is.EqualTo(InvoiceKind.ExpenseBill));
        Assert.That(bill.PurchaseOrderId, Is.Null);
        Assert.That(bill.GoodsAmount, Is.Zero);
        Assert.That(bill.ExpenseLines.Single().Amount, Is.EqualTo(100));
        Assert.That(bill.DueDate, Is.EqualTo(Date.AddDays(30)));
        Assert.That(await Gl.JournalEntries.CountAsync(), Is.Zero);
        Assert.That(await Stock.Movements.CountAsync(), Is.Zero);
        Assert.That(await Po.Receipts.CountAsync(), Is.Zero);
        Assert.That((await service.PrepareExpenseBill(id, vendor.Id, "INTERNET-001", Date, [new(expense.Id, "Internet service", 100)])).Version, Is.EqualTo(bill.Version));
        var preview = await service.ExplainInvoice(id, "PostVendorInvoice", Date);
        Assert.That(preview.Evaluation.Outcome, Is.EqualTo("posted"));
        var command = Guid.NewGuid();
        var journal = await service.PostVendorInvoice(command, id, Date, expectedVersion: bill.Version);
        Assert.That(await service.PostVendorInvoice(command, id, Date, expectedVersion: bill.Version), Is.EqualTo(journal));
        var postings = await Gl.Postings.Where(p => p.JournalEntryId == journal).ToArrayAsync();
        Assert.That(postings.Single(p => p.AccountId == expense.Id).Debit, Is.EqualTo(100));
        Assert.That(postings.Single(p => p.AccountId == accounts.Payables).Credit, Is.EqualTo(100));
        Assert.That((await service.Statement(vendor.Id, Date)).Balance, Is.EqualTo(100));
        Assert.That((await service.CheckOrderCredit(order.Id)).Exposure, Is.EqualTo(150));
        var payment = await service.RecordVendorPayment(Guid.NewGuid(), vendor.Id, Date, 40, "Bank transfer already sent");
        await service.PostVendorPayment(Guid.NewGuid(), payment.Id, Date);
        var appId = Guid.NewGuid();
        var app = await service.ApplyVendorPayment(appId, id, payment.Id, 40, Date);
        Assert.That((await service.ApplyVendorPayment(appId, id, payment.Id, 40, Date)).Id, Is.EqualTo(app.Id));
        Assert.That((await service.Statement(vendor.Id, Date)).Invoices.Single().Remaining, Is.EqualTo(60));
        Assert.That((await service.CheckOrderCredit(order.Id)).Exposure, Is.EqualTo(110));
        Assert.That((await service.Reconcile(Date)).Difference, Is.Zero);
        Assert.That(await Gl.JournalEntries.CountAsync(), Is.EqualTo(2), "Application has no GL effect.");
        Assert.That((await service.GetVendorInvoice(id)).ExpenseLines.Single().AccountId, Is.EqualTo(expense.Id));
        Assert.That((await service.ListVendorInvoices(vendor.Id)).Single().Kind, Is.EqualTo(InvoiceKind.ExpenseBill));
        Assert.That((await service.PayablesHistory(id)).Select(h => h.Operation), Is.EquivalentTo(new[] { "PrepareExpenseBill", "PostVendorInvoice", "ApplyVendorPayment" }));
    }

    [TestCase("0")]
    [TestCase("-1")]
    [TestCase("0.001")]
    public async Task Invalid_bill_money_rolls_back_draft_and_evidence(string amount)
    {
        var expense = await BillExpense();
        var value = decimal.Parse(amount, global::System.Globalization.CultureInfo.InvariantCulture);
        Assert.ThrowsAsync<OperationBlockedException>(() => workflow.PrepareExpenseBill(Guid.NewGuid(), vendor.Id, "BAD", Date, [new(expense.Id, "Bad", value)]));
        Assert.That(await Ap.Invoices.CountAsync(), Is.Zero);
        Assert.That(await Ap.Operations.CountAsync(), Is.Zero);
    }

    [Test]
    public async Task Expense_coding_requires_active_expenses_and_rechecks_eligibility_at_posting()
    {
        var expense = await BillExpense();
        Assert.ThrowsAsync<OperationBlockedException>(() => workflow.PrepareExpenseBill(Guid.NewGuid(), vendor.Id, "ASSET", Date, [new(accounts.Cash, "Not an expense", 10)]));
        var bill = await workflow.PrepareExpenseBill(Guid.NewGuid(), vendor.Id, "ACTIVE", Date, [new(expense.Id, "Internet", 10)]);
        expense.Deactivate(); await Gl.SaveChangesAsync();
        Assert.That((await workflow.ExplainInvoice(bill.Id, "PostVendorInvoice", Date)).Evaluation.Outcome, Is.EqualTo("blocked"));
        Assert.ThrowsAsync<OperationBlockedException>(() => workflow.PostVendorInvoice(Guid.NewGuid(), bill.Id, Date));
        Assert.That(await Gl.JournalEntries.CountAsync(), Is.Zero);
        Assert.That((await workflow.GetVendorInvoice(bill.Id)).Status, Is.EqualTo(DocumentStatus.Draft));
    }

    [Test]
    public async Task Bill_retries_duplicate_numbers_cancel_replacement_and_stale_versions_are_safe()
    {
        var expense = await BillExpense();
        var id = Guid.NewGuid();
        var bill = await workflow.PrepareExpenseBill(id, vendor.Id, "SAME", Date, [new(expense.Id, "Service", 10)]);
        Assert.ThrowsAsync<InvalidOperationException>(() => workflow.PrepareExpenseBill(id, vendor.Id, "SAME", Date, [new(expense.Id, "Service", 11)]));
        Assert.ThrowsAsync<OperationBlockedException>(() => workflow.PrepareExpenseBill(Guid.NewGuid(), vendor.Id, "SAME", Date, [new(expense.Id, "Service", 10)]));
        Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => workflow.PostVendorInvoice(Guid.NewGuid(), id, Date, expectedVersion: Guid.NewGuid()));
        await workflow.CancelDraftVendorInvoice(Guid.NewGuid(), id, "Wrong bill", expectedVersion: bill.Version);
        var replacement = await workflow.PrepareExpenseBill(Guid.NewGuid(), vendor.Id, "SAME", Date, [new(expense.Id, "Replacement", 10)]);
        await workflow.PostVendorInvoice(Guid.NewGuid(), replacement.Id, Date);
        Assert.ThrowsAsync<OperationBlockedException>(() => workflow.CancelDraftVendorInvoice(Guid.NewGuid(), replacement.Id, "Cannot cancel posted"));
        Assert.That(await Ap.Invoices.CountAsync(), Is.EqualTo(2));
    }

    [TestCase("PrepareExpenseBill")]
    [TestCase("ReadAccount")]
    public async Task Bill_creation_authorizes_before_any_effects(string permission)
    {
        var expense = await BillExpense();
        Assert.ThrowsAsync<UnauthorizedAccessException>(() => Make(new Deny(permission)).PrepareExpenseBill(Guid.NewGuid(), vendor.Id, "DENIED", Date, [new(expense.Id, "Service", 10)]));
        Assert.That(await Ap.Invoices.CountAsync(), Is.Zero);
        Assert.That(await Ap.Operations.CountAsync(), Is.Zero);
    }

    [Test]
    public async Task Order_assigned_payment_cannot_settle_a_standalone_bill()
    {
        var expense = await BillExpense();
        var bill = await workflow.PrepareExpenseBill(Guid.NewGuid(), vendor.Id, "UNRELATED", Date, [new(expense.Id, "Service", 10)]);
        await workflow.PostVendorInvoice(Guid.NewGuid(), bill.Id, Date);
        var payment = await Pay(10);
        await workflow.AssignOrderPayment(Guid.NewGuid(), order.Id, payment.Id, "Bank transfer");
        Assert.That((await workflow.ExplainApplication(bill.Id, payment.Id, 10, Date)).Evaluation.Outcome, Is.EqualTo("blocked"));
        Assert.ThrowsAsync<OperationBlockedException>(() => workflow.ApplyVendorPayment(Guid.NewGuid(), bill.Id, payment.Id, 10, Date));
        Assert.That(await Ap.Applications.CountAsync(), Is.Zero);
    }

    [Test]
    public async Task Concurrent_expense_bill_retries_and_posts_never_duplicate_documents_or_journals()
    {
        var expense = await BillExpense();
        var id = Guid.NewGuid();
        var drafts = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ =>
            workflow.PrepareExpenseBill(id, vendor.Id, "RETRY-RACE", Date, [new(expense.Id, "Internet", 100)])));
        Assert.That(drafts.Select(i => i.Id).Distinct().Single(), Is.EqualTo(id));
        Assert.That(await Ap.Invoices.CountAsync(), Is.EqualTo(1));
        Assert.That(await Ap.Operations.CountAsync(), Is.EqualTo(1));
        var command = Guid.NewGuid();
        var posts = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ =>
            workflow.PostVendorInvoice(command, id, Date)));
        Assert.That(posts.Distinct().Count(), Is.EqualTo(1));
        Assert.That(await Gl.JournalEntries.CountAsync(), Is.EqualTo(1));
        Assert.That(await Ap.Operations.CountAsync(), Is.EqualTo(2));
    }

    [Test]
    public async Task Expense_bill_migration_refuses_to_discard_bills()
    {
        var expense = await BillExpense();
        await workflow.PrepareExpenseBill(Guid.NewGuid(), vendor.Id, "RETAIN", Date, [new(expense.Id, "Service", 10)]);
        var prior = Ap.Database.GetMigrations().Single(m => m.EndsWith("_VendorInvoiceCharges", StringComparison.Ordinal));
        Assert.ThrowsAsync<Npgsql.PostgresException>(() => Ap.GetService<IMigrator>().MigrateAsync(prior));
        Assert.That(await Ap.ExpenseInvoiceLines.CountAsync(), Is.EqualTo(1));
    }
}
