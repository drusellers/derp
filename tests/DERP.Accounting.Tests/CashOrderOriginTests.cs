using DERP.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace DERP.Accounting.Tests;

public sealed partial class SalesAccountingTests
{
    private sealed class OriginReadDenied(string verb) : IOperationAuthorizer
    {
        public Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken cancellationToken = default) => Task.FromResult(operation != verb);
    }

    [Test]
    public async Task Receipt_workspace_requires_source_and_cash_read_permission()
    {
        var deniedOrder = new DERP.OrderToCash.SalesAccounting(source, accounts, new FixedTime(), new Actor(), new OriginReadDenied("ReadOrder"));
        Assert.ThrowsAsync<UnauthorizedAccessException>(async () =>
            await deniedOrder.RecordReceipt(Guid.NewGuid(), customer.Id, Date, 25, "Denied origin", order.Id));
        var cash = await workflow.RecordReceipt(Guid.NewGuid(), customer.Id, Date, 25, "Linked draft", order.Id);
        Assert.That((await workflow.OrderFinance(order.Id)).Cash.Single().Id, Is.EqualTo(cash.Id));
        var deniedCash = new DERP.OrderToCash.SalesAccounting(source, accounts, new FixedTime(), new Actor(), new OriginReadDenied("ReadReceipt"));
        Assert.ThrowsAsync<UnauthorizedAccessException>(async () => await deniedCash.OrderFinance(order.Id));
        Assert.That(await Rm.Receipts.CountAsync(), Is.EqualTo(1));
    }

    [Test]
    public async Task Receipt_origin_is_durable_not_funding_and_part_of_replay_identity()
    {
        var id = Guid.NewGuid();
        var receipt = await workflow.RecordReceipt(id, customer.Id, Date, 25, "Order cash", order.Id);
        Assert.That(receipt.SourceOrderId, Is.EqualTo(order.Id));
        Assert.That((await workflow.RecordReceipt(id, customer.Id, Date, 25, "Order cash", order.Id)).Id, Is.EqualTo(id));
        Assert.That((await Rm.Receipts.AsNoTracking().SingleAsync(r => r.Id == id)).SourceOrderId, Is.EqualTo(order.Id));
        Assert.That(await Rm.OrderFunding.CountAsync(), Is.Zero);
        Assert.ThrowsAsync<Npgsql.PostgresException>(async () =>
            await Rm.Database.ExecuteSqlInterpolatedAsync($"UPDATE receivables.receipts SET source_order_id = NULL WHERE id = {id}"));
        Assert.That(await Gl.JournalEntries.CountAsync(), Is.Zero);
        Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await workflow.RecordReceipt(id, customer.Id, Date, 25, "Order cash"));
        Assert.ThrowsAsync<ArgumentException>(async () =>
            await workflow.RecordReceipt(Guid.NewGuid(), Guid.NewGuid(), Date, 25, "Wrong partner", order.Id));
    }
}

public sealed partial class PurchasingAccountingTests
{
    [Test]
    public async Task Order_finance_projects_origin_without_treating_it_as_assignment_and_authorizes_cash()
    {
        var cash = await workflow.RecordVendorPayment(Guid.NewGuid(), vendor.Id, Date, 25, "Order draft", order.Id);
        var snapshot = await workflow.OrderFinance(order.Id);
        Assert.That(snapshot.Cash.Single().Id, Is.EqualTo(cash.Id));
        Assert.That(snapshot.Cash.Single().CanAssign, Is.False);
        Assert.That(snapshot.Cash.Single().AssignedOrderId, Is.Null);
        Assert.ThrowsAsync<UnauthorizedAccessException>(async () =>
            await Make(new Deny("ReadVendorPayment")).OrderFinance(order.Id));
        await workflow.PostVendorPayment(Guid.NewGuid(), cash.Id, Date);
        Assert.That((await workflow.OrderFinance(order.Id)).Cash.Single().CanAssign, Is.True);
    }

    [Test]
    public async Task Payment_origin_is_atomic_authorized_and_not_funding()
    {
        var id = Guid.NewGuid();
        var payment = await workflow.RecordVendorPayment(id, vendor.Id, Date, 25, "Order cash", order.Id);
        Assert.That(payment.SourceOrderId, Is.EqualTo(order.Id));
        await workflow.RecordVendorPayment(id, vendor.Id, Date, 25, "Order cash", order.Id);
        Assert.That((await Ap.Payments.AsNoTracking().SingleAsync(p => p.Id == id)).SourceOrderId, Is.EqualTo(order.Id));
        Assert.That(await Ap.OrderFunding.CountAsync(), Is.Zero);
        Assert.ThrowsAsync<Npgsql.PostgresException>(async () =>
            await Ap.Database.ExecuteSqlInterpolatedAsync($"UPDATE payables.payments SET source_order_id = NULL WHERE id = {id}"));
        Assert.That(await Gl.JournalEntries.CountAsync(), Is.Zero);
        Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await workflow.RecordVendorPayment(id, vendor.Id, Date, 25, "Order cash"));
        Assert.ThrowsAsync<ArgumentException>(async () =>
            await workflow.RecordVendorPayment(Guid.NewGuid(), Guid.NewGuid(), Date, 25, "Wrong partner", order.Id));
        Assert.ThrowsAsync<UnauthorizedAccessException>(async () =>
            await Make(new Deny("ReadPurchaseOrder")).RecordVendorPayment(Guid.NewGuid(), vendor.Id, Date, 25, "Denied", order.Id));
        Assert.ThrowsAsync<ArgumentException>(async () =>
            await workflow.RecordVendorPayment(Guid.NewGuid(), vendor.Id, Date, 25, "Missing origin", Guid.NewGuid()));
        Assert.That(await Ap.Payments.CountAsync(), Is.EqualTo(1));
    }
}
