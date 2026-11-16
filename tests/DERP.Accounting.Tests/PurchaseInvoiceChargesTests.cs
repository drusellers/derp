using DERP.Abstractions;
using DERP.GL;
using DERP.Payables;
using DERP.ProcureToPay;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace DERP.Accounting.Tests;

public sealed partial class PurchasingAccountingTests
{
    private async Task<PurchasingAccounts> ChargeAccounts()
    {
        var freight = new Account("6100", "Inbound freight expense", AccountType.Expense);
        var tax = new Account("6200", "Nonrecoverable purchase tax", AccountType.Expense);
        Gl.AddRange(freight, tax); await Gl.SaveChangesAsync();
        return accounts with { FreightExpense = freight.Id, PurchaseTaxExpense = tax.Id };
    }

    [Test]
    public async Task Vendor_invoice_charges_post_separate_expenses_and_reconcile_goods_accrual_and_full_ap()
    {
        await Receive();
        var mappings = await ChargeAccounts();
        var charged = Make(configuration: mappings);
        var id = Guid.NewGuid();
        var invoice = await charged.PrepareVendorInvoice(id, order.Id, "CHARGED", Date, freightAmount: 7.50m, taxAmount: 4.60m);
        Assert.That(invoice.GoodsAmount, Is.EqualTo(50));
        Assert.That(invoice.Total, Is.EqualTo(62.10m));
        Assert.That(await Gl.JournalEntries.CountAsync(), Is.EqualTo(1), "Receiving the bill only saves a draft.");
        Assert.That((await charged.PrepareVendorInvoice(id, order.Id, "CHARGED", Date,
            freightAmount: 7.50m, taxAmount: 4.60m)).Id, Is.EqualTo(id));
        Assert.ThrowsAsync<InvalidOperationException>(async () => await charged.PrepareVendorInvoice(id, order.Id,
            "CHARGED", Date, freightAmount: 8, taxAmount: 4.60m));

        var command = Guid.NewGuid();
        var journal = await charged.PostVendorInvoice(command, id, Date);
        Assert.That(await charged.PostVendorInvoice(command, id, Date), Is.EqualTo(journal));
        var postings = await Gl.Postings.AsNoTracking().Where(p => p.JournalEntryId == journal).ToListAsync();
        Assert.That(postings.Single(p => p.AccountId == accounts.ReceivedNotInvoiced).Debit, Is.EqualTo(50));
        Assert.That(postings.Single(p => p.AccountId == mappings.FreightExpense).Debit, Is.EqualTo(7.50m));
        Assert.That(postings.Single(p => p.AccountId == mappings.PurchaseTaxExpense).Debit, Is.EqualTo(4.60m));
        Assert.That(postings.Single(p => p.AccountId == accounts.Payables).Credit, Is.EqualTo(62.10m));
        Assert.That((await charged.ReconcileReceiving(Date)).Difference, Is.Zero);
        Assert.That((await charged.ReconcileReceiving(Date)).Subledger, Is.Zero);
        Assert.That((await charged.Reconcile(Date)).Subledger, Is.EqualTo(62.10m));
        Assert.That((await charged.Reconcile(Date)).Difference, Is.Zero);
        var review = (await charged.OrderFinance(order.Id)).Invoices.Single();
        Assert.That(review.Shipping, Is.EqualTo(7.50m));
        Assert.That(review.Tax, Is.EqualTo(4.60m));
        var payment = await Pay(62.10m);
        await charged.ApplyVendorPayment(Guid.NewGuid(), id, payment.Id, 62.10m, Date);
        Assert.That((await charged.Statement(vendor.Id, Date)).Balance, Is.Zero);
    }

    [Test]
    public async Task Missing_charge_accounts_block_posting_without_mutating_the_draft_or_goods_accrual()
    {
        await Receive();
        var invoice = await workflow.PrepareVendorInvoice(Guid.NewGuid(), order.Id, "MISSING-EXPENSE", Date,
            freightAmount: 5, taxAmount: 2);
        var preview = await workflow.ExplainInvoice(invoice.Id, "PostVendorInvoice", Date);
        Assert.That(preview.Evaluation.Outcome, Is.EqualTo("blocked"));
        Assert.ThrowsAsync<OperationBlockedException>(async () => await workflow.PostVendorInvoice(Guid.NewGuid(), invoice.Id, Date));
        Assert.That((await Ap.Invoices.AsNoTracking().SingleAsync(i => i.Id == invoice.Id)).Status, Is.EqualTo(DocumentStatus.Draft));
        Assert.That(await Gl.JournalEntries.CountAsync(), Is.EqualTo(1));
        Assert.That((await workflow.ReconcileReceiving(Date)).Subledger, Is.EqualTo(50));
    }

    [TestCase("-1", "0")]
    [TestCase("0", "-1")]
    [TestCase("0.001", "0")]
    [TestCase("0", "1.001")]
    public async Task Invalid_charges_have_matching_preview_and_command_failures(string freight, string tax)
    {
        await Receive();
        var f = decimal.Parse(freight, global::System.Globalization.CultureInfo.InvariantCulture);
        var t = decimal.Parse(tax, global::System.Globalization.CultureInfo.InvariantCulture);
        var preview = await workflow.ExplainPreparation(order.Id, "BAD", Date, null, freightAmount: f, taxAmount: t);
        Assert.That(preview.Evaluation.Outcome, Is.EqualTo("blocked"));
        Assert.ThrowsAsync<OperationBlockedException>(async () => await workflow.PrepareVendorInvoice(Guid.NewGuid(),
            order.Id, "BAD", Date, freightAmount: f, taxAmount: t));
        Assert.That(await Ap.Invoices.CountAsync(), Is.Zero);
    }

    [Test]
    public async Task Charge_migration_preserves_legacy_invoice_totals_lines_and_evidence()
    {
        await Receive();
        var invoice = await Prepare();
        await workflow.PostVendorInvoice(Guid.NewGuid(), invoice.Id, Date);
        var evidence = await Ap.Operations.AsNoTracking().OrderBy(o => o.Id).Select(o => o.EvidenceJson).ToArrayAsync();
        var previous = Ap.Database.GetMigrations().Single(m => m.EndsWith("_CashOrderOrigin", StringComparison.Ordinal));
        await Ap.GetService<IMigrator>().MigrateAsync(previous);
        await Ap.Database.MigrateAsync();
        var retained = await Ap.Invoices.AsNoTracking().Include(i => i.Lines).SingleAsync(i => i.Id == invoice.Id);
        Assert.That(retained.Total, Is.EqualTo(50));
        Assert.That(retained.Lines.Sum(l => l.Amount), Is.EqualTo(50));
        Assert.That(retained.FreightAmount, Is.Zero);
        Assert.That(retained.TaxAmount, Is.Zero);
        Assert.That(retained.Status, Is.EqualTo(DocumentStatus.Posted));
        Assert.That(await Ap.Operations.AsNoTracking().OrderBy(o => o.Id).Select(o => o.EvidenceJson).ToArrayAsync(), Is.EqualTo(evidence));
    }

    [Test]
    public async Task Charge_migration_refuses_to_discard_retained_nonzero_vendor_charges()
    {
        await Receive();
        var invoice = await workflow.PrepareVendorInvoice(Guid.NewGuid(), order.Id, "RETAIN-CHARGES", Date, freightAmount: 2);
        var previous = Ap.Database.GetMigrations().Single(m => m.EndsWith("_CashOrderOrigin", StringComparison.Ordinal));
        Assert.ThrowsAsync<Npgsql.PostgresException>(() => Ap.GetService<IMigrator>().MigrateAsync(previous));
        // Earlier migrations may have been rolled back before the charge-retention guard failed.
        await Ap.Database.MigrateAsync();
        Assert.That((await Ap.Invoices.AsNoTracking().SingleAsync(i => i.Id == invoice.Id)).FreightAmount, Is.EqualTo(2));
    }

    [Test]
    public async Task Charges_are_per_bill_not_reallocated_to_remaining_receipts_after_partial_matching_or_cancellation()
    {
        var receipt = await Receive();
        var line = receipt.Lines.Single().Id;
        var first = await workflow.PrepareVendorInvoice(Guid.NewGuid(), order.Id, "PART-1", Date,
            quantities: new Dictionary<Guid, decimal> { [line] = 4 }, freightAmount: 3, taxAmount: 1);
        Assert.That(first.Total, Is.EqualTo(24));
        var second = await workflow.PrepareVendorInvoice(Guid.NewGuid(), order.Id, "PART-2", Date);
        Assert.That(second.Total, Is.EqualTo(30));
        Assert.That(second.FreightAmount, Is.Zero);
        await workflow.CancelDraftVendorInvoice(Guid.NewGuid(), first.Id, "Replace billed charges");
        var replacement = await workflow.PrepareVendorInvoice(Guid.NewGuid(), order.Id, "PART-1", Date,
            freightAmount: 2, taxAmount: 1);
        Assert.That(replacement.GoodsAmount, Is.EqualTo(20));
        Assert.That(replacement.Total, Is.EqualTo(23));
        Assert.That((await Ap.Invoices.AsNoTracking().SingleAsync(i => i.Id == first.Id)).FreightAmount, Is.EqualTo(3));
    }
}
