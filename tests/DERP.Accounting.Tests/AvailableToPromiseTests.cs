using DERP.Planning;
using DERP.Abstractions;
using DERP.Stock;
using Microsoft.EntityFrameworkCore;

namespace DERP.Accounting.Tests;

public sealed partial class PurchasingAccountingTests
{
    private AvailableToPromiseInquiry Atp(IOperationAuthorizer? permissions = null) =>
        new(source, new FixedTime(), permissions ?? new Allow());

    [Test]
    public async Task Atp_nets_unreceived_purchases_and_unshipped_demand_without_reserving_stock()
    {
        await workflow.SchedulePurchaseOrderLine(Guid.NewGuid(), order.Id, lineId, warehouse.Id, Date.AddDays(2));
        await Receive(4);
        var demand = await Demand(3);
        var count = await Po.Operations.CountAsync();
        var result = (await Atp().Read([item.Id]))[item.Id];
        Assert.Multiple(() =>
        {
            Assert.That(result.OnHand, Is.EqualTo(4));
            Assert.That(result.Demand, Is.EqualTo(3));
            Assert.That(result.OnOrder, Is.EqualTo(6));
            Assert.That(result.AvailableNow, Is.EqualTo(1));
            Assert.That(result.Receipts.Single(), Is.EqualTo(new PromiseReceipt(Date.AddDays(2), 6, true)));
            Assert.That(result.Dates.Last().Quantity, Is.EqualTo(7));
        });
        Assert.That(await Po.Operations.CountAsync(), Is.EqualTo(count));
        await demand.Workflow.AllocateAndShipOrder(Guid.NewGuid(), demand.OrderId, Date, [new(demand.LineId, warehouse.DefaultBinId, 2)]);
        var after = (await Atp().Read([item.Id]))[item.Id];
        Assert.That(after.OnHand, Is.EqualTo(2));
        Assert.That(after.Demand, Is.EqualTo(1));
        Assert.That(after.AvailableNow, Is.EqualTo(1), "Shipping reduces stock and outstanding demand together.");
        foreach (var operation in new[] { "ReadPlanning", "ReadStock", "ReadOrder", "ReadPurchaseOrder" })
            Assert.ThrowsAsync<UnauthorizedAccessException>(() => Atp(new Deny(operation)).Read([item.Id]));
    }

    [Test]
    public async Task Atp_keeps_unscheduled_supply_on_order_but_withholds_unknown_demand()
    {
        var initial = (await Atp().Read([item.Id]))[item.Id];
        Assert.That(initial.OnOrder, Is.EqualTo(10));
        Assert.That(initial.Receipts.Single(), Is.EqualTo(new PromiseReceipt(null, 10, false)));
        Assert.That(initial.AvailableNow, Is.Zero);
        await Demand(2, schedule: false);
        var incomplete = (await Atp().Read([item.Id]))[item.Id];
        Assert.That(incomplete.AvailableNow, Is.Null);
        Assert.That(incomplete.Dates, Is.Empty);
    }

    [TestCase(-1)]
    [TestCase(0)]
    [TestCase(1)]
    public async Task Atp_excludes_overdue_receipts_and_never_calls_expected_today_stock_on_hand(int days)
    {
        // Advance the inquiry clock, not the commercial order date, to test an overdue receipt.
        await workflow.SchedulePurchaseOrderLine(Guid.NewGuid(), order.Id, lineId, warehouse.Id, Date.AddDays(Math.Max(0, days)));
        var inquiry = new AvailableToPromiseInquiry(source, days < 0 ? new NextDayPromiseClock() : new FixedTime(), new Allow());
        var result = (await inquiry.Read([item.Id]))[item.Id];
        Assert.That(result.AvailableNow, Is.Zero);
        Assert.That(result.OnHand, Is.Zero);
        Assert.That(result.Receipts.Single().Usable, Is.EqualTo(days >= 0));
        Assert.That(result.Dates.Last().Quantity, Is.EqualTo(days >= 0 ? 10 : 0));
    }

    private sealed class NextDayPromiseClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now.AddDays(1);
    }

    [Test]
    public async Task Atp_reports_inactive_stock_but_does_not_offer_it_or_incoming_receipts()
    {
        await workflow.SchedulePurchaseOrderLine(Guid.NewGuid(), order.Id, lineId, warehouse.Id, Date.AddDays(2));
        await new StockOperations(source, new Actor("atp-test"), new FixedTime(), new Allow(), eventPublishers: DERP.ApplicationComposition.EventPublisherComposition.Create(new Actor("atp-test")))
            .Receive(Guid.NewGuid(), item.Id, warehouse.DefaultBinId, 5, Date, "Inventory");
        warehouse.Deactivate();
        await contexts.OfType<DERP.Warehouse.WarehouseDbContext>().Single().SaveChangesAsync();
        var result = (await Atp().Read([item.Id]))[item.Id];
        Assert.That(result.OnHand, Is.EqualTo(5));
        Assert.That(result.AvailableNow, Is.Zero);
        Assert.That(result.Receipts.Single().Usable, Is.False);
    }
}
