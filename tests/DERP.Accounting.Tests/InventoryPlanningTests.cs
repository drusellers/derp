using System.Diagnostics;
using DERP.Abstractions;
using DERP.Stock;
using DERP.Warehouse;
using DERP.Planning;
using Microsoft.EntityFrameworkCore;

namespace DERP.Accounting.Tests;

public sealed partial class PurchasingAccountingTests
{
    private InventoryPlanningInquiry Inventory(IOperationAuthorizer? permissions = null) => new(source, new FixedTime(), permissions ?? new Allow());

    [Test]
    public async Task Inventory_inquiry_matches_pair_calculations_and_separates_draft_intent()
    {
        var p = (await Recommend()).Single();
        await Proposals().Convert(Conversion(p, 5));
        var before = await Planning.Operations.CountAsync();
        foreach (var request in new[] { new InventoryPlanningRequest(item.Id, null, Date), new(null, warehouse.Id, Date), new(null, null, Date, true) })
        {
            var result = await Inventory().Read(request);
            var row = result.Rows.Single(r => r.ItemId == item.Id && r.WarehouseId == warehouse.Id);
            var pair = await Planner().PreviewShortages(item.Id, warehouse.Id, Date);
            var buying = await Proposals().Preview(item.Id, warehouse.Id, Date);
            Assert.Multiple(() =>
            {
                Assert.That(row.OnHand, Is.EqualTo(pair.OnHand));
                Assert.That(row.PhysicalShortage, Is.EqualTo(pair.Calculation.TotalShortage));
                Assert.That(row.BuyingNeed, Is.EqualTo(buying.Calculation.TotalShortage));
                Assert.That(row.DraftIntent, Is.EqualTo(5));
                Assert.That(row.CanRefresh, Is.True);
            });
        }
        Assert.That(await Planning.Operations.CountAsync(), Is.EqualTo(before));
    }

    [Test]
    public async Task Inventory_unscheduled_inputs_without_stock_are_visible_once_and_never_allocated()
    {
        await workflow.CancelPurchaseOrder(Guid.NewGuid(), order.Id, "No incoming");
        await Demand(9, schedule: false);
        var result = await Inventory().Read(new(null, null, Date, true));
        Assert.That(result.Count, Is.Zero);
        Assert.That(result.UnassignedCount, Is.EqualTo(1));
        Assert.That(result.Unassigned.Single().Quantity, Is.EqualTo(9));
        var atWarehouse = await Inventory().Read(new(null, warehouse.Id, Date));
        Assert.That(atWarehouse.UnassignedCount, Is.EqualTo(1));
        var all = await Inventory().Read(new(item.Id, null, Date, ShowAll: true));
        Assert.That(all.Rows.All(r => !r.IsComplete && r.Demand == 0), Is.True);
    }

    [Test]
    public async Task Inventory_paging_authorizes_off_page_pairs_and_never_pools_warehouses()
    {
        await Recommend();
        var other = new WarehouseFacility("ZZZ", "Other");
        var db = contexts.OfType<WarehouseDbContext>().Single(); db.Add(other); await db.SaveChangesAsync();
        var first = await Inventory().Read(new(item.Id, null, Date, ShowAll: true, Limit: 1));
        var second = await Inventory().Read(new(item.Id, null, Date, ShowAll: true, Limit: 1, Offset: 1));
        Assert.That(first.Count, Is.EqualTo(2));
        Assert.That(first.Rows.Single().WarehouseId, Is.Not.EqualTo(second.Rows.Single().WarehouseId));
        Assert.That(first.Rows.Concat(second.Rows).Single(r => r.WarehouseId == other.Id).PhysicalShortage, Is.Zero);
        Assert.ThrowsAsync<UnauthorizedAccessException>(() => Inventory(new InventoryDeny(other.Id)).Read(new(item.Id, null, Date, ShowAll: true, Limit: 1)));
        foreach (var denied in new[] { "ReadOrder", "ReadVendor", "ReadStock", "ReadSupplierItems" })
            Assert.ThrowsAsync<UnauthorizedAccessException>(() => Inventory(new Deny(denied)).Read(new(null, null, Date)));
        Assert.ThrowsAsync<ArgumentException>(() => Inventory().Read(new(null, null, Date, Limit: 101)));
    }
    [Test]
    public async Task Inventory_snapshot_stays_consistent_during_concurrent_receipt()
    {
        var stock = new StockOperations(source,new Actor("inventory-test"),new FixedTime(),new Allow(), eventPublishers: DERP.ApplicationComposition.EventPublisherComposition.Create(new Actor("inventory-test")));
        await stock.Receive(Guid.NewGuid(),item.Id,warehouse.DefaultBinId,5,Date,"Before snapshot");
        var gate = new InventoryGate();
        var read = Inventory(gate).Read(new(null,null,Date));
        await gate.Entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
        try { await stock.Receive(Guid.NewGuid(),item.Id,warehouse.DefaultBinId,1,Date,"Concurrent receipt"); }
        finally { gate.Continue.TrySetResult(); }
        Assert.That((await read).Rows.Single(r => r.ItemId==item.Id && r.WarehouseId==warehouse.Id).OnHand,Is.EqualTo(5));
        Assert.That((await Inventory().Read(new(item.Id,warehouse.Id,Date))).Rows.Single().OnHand,Is.EqualTo(6));
    }

    [Test]
    public async Task Inventory_SQL_calls_grow_by_batches_not_by_item_warehouse_pair()
    {
        await Recommend();
        var db=contexts.OfType<WarehouseDbContext>().Single();
        for (var i=0;i<51;i++) db.Add(new WarehouseFacility($"BATCH-{i:000}","Batch warehouse"));
        await db.SaveChangesAsync();
        var calls=0;
        using var listener=new ActivityListener
        {
            ShouldListenTo=s=>s.Name.StartsWith("Npgsql",StringComparison.Ordinal),
            Sample=(ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
            ActivityStopped=_=>Interlocked.Increment(ref calls)
        };
        ActivitySource.AddActivityListener(listener);
        await Inventory().Read(new(item.Id,warehouse.Id,Date));
        var one=calls; calls=0;
        var many=await Inventory().Read(new(item.Id,null,Date,ShowAll:true,Limit:1));
        Assert.That(many.Count,Is.EqualTo(52));
        Assert.That(one,Is.GreaterThan(0),"Driver instrumentation must observe SQL activity.");
        Assert.That(calls,Is.LessThan(one*3),"52 scopes require two fact batches, not 52 pair previews.");
        var exceptionPage=await Inventory().Read(new(item.Id,null,Date,ExceptionsOnly:true,ShowAll:true,Limit:1));
        Assert.That(exceptionPage.Rows.Single().WarehouseId,Is.EqualTo(warehouse.Id),"Exception filtering precedes result pagination.");
    }

    [Test]
    public async Task Inventory_movement_deltas_multiple_units_and_inactive_warehouses_remain_separate()
    {
        await Recommend();
        var places=contexts.OfType<WarehouseDbContext>().Single();
        var east=new WarehouseFacility("EAST","East"); places.Add(east); await places.SaveChangesAsync();
        var masters=contexts.OfType<DERP.Inventory.InventoryDbContext>().Single();
        var other=new DERP.Inventory.Item("OTHER","Other item",stockingUnit:"LB"); masters.Add(other); await masters.SaveChangesAsync();
        var stock=new StockOperations(source,new Actor("inventory-test"),new FixedTime(),new Allow(), eventPublishers: DERP.ApplicationComposition.EventPublisherComposition.Create(new Actor("inventory-test")));
        await stock.Receive(Guid.NewGuid(),item.Id,warehouse.DefaultBinId,6,Date,"Opening");
        await stock.Receive(Guid.NewGuid(),item.Id,east.DefaultBinId,10,Date,"Other warehouse");
        await stock.Issue(Guid.NewGuid(),item.Id,warehouse.DefaultBinId,1,Date,"Usage");
        await stock.Adjust(Guid.NewGuid(),item.Id,warehouse.DefaultBinId,-1,Date,"Count correction");
        await stock.Transfer(Guid.NewGuid(),item.Id,warehouse.DefaultBinId,east.DefaultBinId,2,Date,"Relocate");
        await stock.Receive(Guid.NewGuid(),other.Id,warehouse.DefaultBinId,1.5m,Date,"Other unit");
        warehouse.Deactivate(); await places.SaveChangesAsync();
        var result=await Inventory().Read(new(null,null,Date));
        Assert.That(result.Count,Is.EqualTo(3));
        var main=result.Rows.Single(r=>r.ItemId==item.Id && r.WarehouseId==warehouse.Id);
        Assert.That(main.OnHand,Is.EqualTo(2));
        Assert.That(main.PhysicalShortage,Is.EqualTo(10),"East's stock cannot cover Main's demand.");
        Assert.That(main.WarehouseActive,Is.False); Assert.That(main.CanRefresh,Is.False);
        Assert.That(result.Rows.Single(r=>r.WarehouseId==east.Id).OnHand,Is.EqualTo(12));
        Assert.That(result.Rows.Single(r=>r.ItemId==other.Id).StockingUnit,Is.EqualTo("LB"));
        Assert.That(result.Rows.Single(r=>r.ItemId==other.Id).OnHand,Is.EqualTo(1.5m));
        foreach(var row in result.Rows) Assert.That(row.OnHand,Is.EqualTo(await Stock.ByWarehouse().Where(q => q.ItemId == row.ItemId && q.WarehouseId == row.WarehouseId).Select(q => q.Quantity).SingleAsync()));
    }

    private sealed class InventoryGate : IOperationAuthorizer
    {
        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Continue { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private bool entered;
        public async Task<bool> IsAllowed(string operation,Guid resourceId,CancellationToken ct=default)
        {
            if (!entered) { entered=true; Entered.TrySetResult(); await Continue.Task.WaitAsync(ct); }
            return true;
        }
    }
    private sealed class InventoryDeny(Guid id) : IOperationAuthorizer
    {
        public Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken ct = default) => Task.FromResult(resourceId != id);
    }
}
