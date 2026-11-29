using DERP.GL;
using Microsoft.EntityFrameworkCore;

namespace DERP.Accounting.Tests;

public sealed partial class SalesAccountingTests
{
    [Test]
    public async Task Closed_period_rolls_back_AR_invoice_and_cash_posting_but_completed_replay_still_works()
    {
        var invoice = await Prepare();
        var cash = await workflow.CreateReceipt(Guid.NewGuid(), customer.Id, Date, 40, "Bank");
        var service = new GlPeriodOperations(source, new FixedTime(), new Actor(), new AllowOperations());
        var month = (await service.List(Date.Year)).Single(p => p.Month == Date.Month);
        await service.Close(Guid.NewGuid(), month.Id, month.Version, "Month reviewed");
        var history = await contexts.OfType<DERP.Sales.SalesDbContext>().Single().Operations.CountAsync();
        Assert.ThrowsAsync<InvalidOperationException>(async () => await workflow.PostInvoice(invoice.Id, Date));
        Assert.ThrowsAsync<InvalidOperationException>(async () => await workflow.PostReceipt(cash.Id, Date));
        Rm.ChangeTracker.Clear();
        Assert.That((await Rm.Invoices.SingleAsync(i => i.Id == invoice.Id)).Status, Is.EqualTo(DERP.Receivables.DocumentStatus.Draft));
        Assert.That((await Rm.Receipts.SingleAsync(r => r.Id == cash.Id)).Status, Is.EqualTo(DERP.Receivables.DocumentStatus.Draft));
        Assert.That(await Gl.JournalEntries.CountAsync(), Is.Zero);
        Assert.That(await contexts.OfType<DERP.Sales.SalesDbContext>().Single().Operations.CountAsync(), Is.EqualTo(history));
        month = (await service.List(Date.Year)).Single(p => p.Month == Date.Month);
        await service.Reopen(Guid.NewGuid(), month.Id, month.Version, "Late invoice");
        var posted = await workflow.PostInvoice(invoice.Id, Date);
        await workflow.PostReceipt(cash.Id, Date);
        month = (await service.List(Date.Year)).Single(p => p.Month == Date.Month);
        await service.Close(Guid.NewGuid(), month.Id, month.Version, "Correction complete");
        Assert.That(await workflow.PostInvoice(invoice.Id, Date), Is.EqualTo(posted));
        await workflow.PostReceipt(cash.Id, Date);
        Assert.That(await Gl.JournalEntries.CountAsync(), Is.EqualTo(2));
    }
}

public sealed partial class PurchasingAccountingTests
{
    [Test]
    public async Task Closed_period_rolls_back_physical_receiving_Stock_GL_and_receipts()
    {
        await EnsureReceiptSchedule();
        var service = new GlPeriodOperations(source, new FixedTime(), new Actor("purchase-test"), new Allow());
        var month = (await service.List(Date.Year)).Single(p => p.Month == Date.Month);
        await service.Close(Guid.NewGuid(), month.Id, month.Version, "Month reviewed");
        var history = await Po.Operations.CountAsync();
        var command = Guid.NewGuid();
        Assert.ThrowsAsync<InvalidOperationException>(async () => await workflow.ReceivePurchaseOrder(command, order.Id, Date, [new(lineId, warehouse.DefaultBinId, 10)]));
        Assert.That(await Po.Receipts.CountAsync(), Is.Zero);
        Assert.That(await Stock.Movements.CountAsync(), Is.Zero);
        Assert.That(await Gl.JournalEntries.CountAsync(), Is.Zero);
        Assert.That(await Po.Operations.CountAsync(), Is.EqualTo(history));
        month = (await service.List(Date.Year)).Single(p => p.Month == Date.Month);
        await service.Reopen(Guid.NewGuid(), month.Id, month.Version, "Late receipt");
        var receipt = await workflow.ReceivePurchaseOrder(command, order.Id, Date, [new(lineId, warehouse.DefaultBinId, 10)]);
        month = (await service.List(Date.Year)).Single(p => p.Month == Date.Month);
        await service.Close(Guid.NewGuid(), month.Id, month.Version, "Receipt corrected");
        Assert.That((await workflow.ReceivePurchaseOrder(command, order.Id, Date, [new(lineId, warehouse.DefaultBinId, 10)])).Id, Is.EqualTo(receipt.Id));
        Assert.That(await Po.Receipts.CountAsync(), Is.EqualTo(1));
    }

    [Test]
    public async Task Closed_period_rolls_back_AP_invoice_and_payment_without_orphan_journals_or_success_history()
    {
        await Receive();
        var invoice = await Prepare();
        var payment = await workflow.RecordVendorPayment(Guid.NewGuid(), vendor.Id, Date, 50, "Bank");
        var service = new GlPeriodOperations(source, new FixedTime(), new Actor("purchase-test"), new Allow());
        var month = (await service.List(Date.Year)).Single(p => p.Month == Date.Month);
        await service.Close(Guid.NewGuid(), month.Id, month.Version, "Month reviewed");
        var history = await Ap.Operations.CountAsync();
        var invoiceCommand = Guid.NewGuid(); var paymentCommand = Guid.NewGuid();
        Assert.ThrowsAsync<InvalidOperationException>(async () => await workflow.PostVendorInvoice(invoiceCommand, invoice.Id, Date));
        Assert.ThrowsAsync<InvalidOperationException>(async () => await workflow.PostVendorPayment(paymentCommand, payment.Id, Date));
        Ap.ChangeTracker.Clear();
        Assert.That((await Ap.Invoices.SingleAsync(i => i.Id == invoice.Id)).Status, Is.EqualTo(DERP.Payables.DocumentStatus.Draft));
        Assert.That((await Ap.Payments.SingleAsync(p => p.Id == payment.Id)).Status, Is.EqualTo(DERP.Payables.DocumentStatus.Draft));
        Assert.That(await Ap.Operations.CountAsync(), Is.EqualTo(history));
        Assert.That(await Gl.JournalEntries.CountAsync(), Is.EqualTo(1));
        month = (await service.List(Date.Year)).Single(p => p.Month == Date.Month);
        await service.Reopen(Guid.NewGuid(), month.Id, month.Version, "Late AP documents");
        var posted = await workflow.PostVendorInvoice(invoiceCommand, invoice.Id, Date);
        await workflow.PostVendorPayment(paymentCommand, payment.Id, Date);
        month = (await service.List(Date.Year)).Single(p => p.Month == Date.Month);
        await service.Close(Guid.NewGuid(), month.Id, month.Version, "AP corrected");
        Assert.That(await workflow.PostVendorInvoice(invoiceCommand, invoice.Id, Date), Is.EqualTo(posted));
        await workflow.PostVendorPayment(paymentCommand, payment.Id, Date);
        Assert.That(await Gl.JournalEntries.CountAsync(), Is.EqualTo(3));
    }
}
