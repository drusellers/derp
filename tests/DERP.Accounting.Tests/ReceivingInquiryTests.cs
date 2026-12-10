namespace DERP.Accounting.Tests;

public sealed partial class PurchasingAccountingTests
{
    [Test]
    public async Task Vendor_statement_keeps_invoice_and_unapplied_payment_on_one_snapshot_during_application()
    {
        await Receive();
        var invoice = await Prepare();
        await workflow.PostVendorInvoice(Guid.NewGuid(), invoice.Id, Date);
        var payment = await Pay(20, Date);
        var reads = Enumerable.Range(0, 12).Select(async _ =>
        {
            var statement = await workflow.Statement(vendor.Id, Date);
            Assert.That(statement.Balance, Is.EqualTo(30));
            Assert.That(statement.Invoices.Single().Remaining,
                Is.EqualTo(30 + statement.Payments.Sum(p => p.Remaining)));
        });
        await Task.WhenAll(reads.Append(workflow.ApplyVendorPayment(Guid.NewGuid(), invoice.Id, payment.Id, 20, Date)));
        var after = await workflow.Statement(vendor.Id, Date);
        Assert.That(after.Invoices.Single().Remaining, Is.EqualTo(30));
        Assert.That(after.Payments, Is.Empty);
    }

    [Test]
    public async Task Receiving_inquiry_keeps_detail_and_GL_on_one_snapshot_during_posting()
    {
        await Receive(date: Date.AddDays(1));
        var invoice = await Prepare();
        Assert.That((await workflow.ReceivingInquiry(Date)).Statement.Balance, Is.Zero);
        var inclusive = await workflow.ReceivingInquiry(Date.AddDays(1));
        Assert.That(inclusive.Statement.Balance, Is.EqualTo(50));
        Assert.That(inclusive.Reconciliation.GeneralLedger, Is.EqualTo(50));

        var reads = Enumerable.Range(0, 12).Select(async _ =>
        {
            var report = await workflow.ReceivingInquiry(Date.AddDays(2));
            Assert.That(report.Statement.Balance, Is.EqualTo(report.Reconciliation.Subledger));
            Assert.That(report.Reconciliation.Difference, Is.Zero);
            Assert.That(report.Statement.Balance, Is.EqualTo(0).Or.EqualTo(50));
        });
        await Task.WhenAll(reads.Append(workflow.PostVendorInvoice(Guid.NewGuid(), invoice.Id, Date.AddDays(2))));
        var after = await workflow.ReceivingInquiry(Date.AddDays(2));
        Assert.That(after.Statement.Balance, Is.Zero);
        Assert.That(after.Reconciliation.Difference, Is.Zero);
    }
}
