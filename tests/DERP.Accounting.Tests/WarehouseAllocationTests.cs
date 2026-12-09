using DERP.Abstractions;
using DERP.OrderToCash;
using DERP.Sales;
using DERP.Stock;
using DERP.Warehouse;
using Microsoft.EntityFrameworkCore;

namespace DERP.Accounting.Tests;

public sealed partial class SalesAccountingTests
{
    private async Task<(Guid OrderId, Guid LineId)> AllocationDemand(decimal quantity = 10)
    {
        var id = Guid.NewGuid();
        await workflow.CreateOrder(Guid.NewGuid(), id, customer.Id, Date);
        await workflow.AddOrderLine(Guid.NewGuid(), id, item.Id, quantity, 50);
        await workflow.SubmitAndApproveOrder(Guid.NewGuid(), id);
        var lineId = await contexts.OfType<SalesDbContext>().Single().SalesOrderLines
            .Where(l => l.SalesOrderId == id).Select(l => l.Id).SingleAsync();
        return (id, lineId);
    }

    private async Task<(Guid OrderId, Guid LineId, WarehouseFacility Warehouse, StockOperations Stock)> AllocationScenario()
    {
        var demand = await AllocationDemand();
        var db = contexts.OfType<WarehouseDbContext>().Single();
        var facility = new WarehouseFacility("ALLOC", "Allocation warehouse");
        db.Add(facility); await db.SaveChangesAsync();
        var stock = new StockOperations(source, new Actor(), new FixedTime(), new AllowOperations(), eventPublishers: DERP.ApplicationComposition.EventPublisherComposition.Create(new Actor()));
        await stock.Receive(Guid.NewGuid(), item.Id, facility.DefaultBinId, 10, Date, "Opening bin stock");
        await workflow.ScheduleOrderLine(Guid.NewGuid(), demand.OrderId, demand.LineId, facility.Id, Date);
        return (demand.OrderId, demand.LineId, facility, stock);
    }

    [TestCase(false), TestCase(true), Category("WarehouseAllocation")]
    public async Task Quick_shipping_blocked_preview_and_execution_keep_the_same_graph_without_provisional_grants(bool wrongWarehouse)
    {
        var s = await AllocationScenario();
        if (wrongWarehouse)
        {
            var other = new WarehouseFacility("ELSEWHERE", "Different scheduled warehouse");
            var db = contexts.OfType<WarehouseDbContext>().Single();
            db.Add(other); await db.SaveChangesAsync();
            await workflow.ScheduleOrderLine(Guid.NewGuid(), s.OrderId, s.LineId, other.Id, Date);
        }
        else await s.Stock.Issue(Guid.NewGuid(), item.Id, s.Warehouse.DefaultBinId, 9, Date, "Leave one available");
        ShippingSelection[] selected = [new(s.LineId, s.Warehouse.DefaultBinId, 2)];
        var preview = await workflow.ExplainAllocateAndShip(s.OrderId, Date, selected);
        Assert.That(preview.Evaluation.Outcome, Is.EqualTo("blocked"));
        var blocked = Assert.ThrowsAsync<OperationBlockedException>(async () =>
            await workflow.AllocateAndShipOrder(Guid.NewGuid(), s.OrderId, Date, selected))!;
        Assert.That(blocked.Evaluation.GraphId, Is.EqualTo(preview.GraphId));
        Assert.That(blocked.Evaluation.Steps, Is.EqualTo(preview.Evaluation.Steps));
        Assert.That(await contexts.OfType<WarehouseDbContext>().Single().AllocationGrants.CountAsync(), Is.Zero);
        Assert.That(await Sales.Shipments.CountAsync(), Is.Zero);
    }

    [Test, Category("WarehouseAllocation")]
    public async Task Bin_allocations_protect_all_withdrawals_and_partial_shipping_and_release_reconcile()
    {
        var s = await AllocationScenario();
        var bin = s.Warehouse.DefaultBinId;
        var command = Guid.NewGuid();
        var grant = (await workflow.AllocateOrderStock(command, s.OrderId, [new(s.LineId, bin, 6)])).Single();
        Assert.That((await workflow.AllocateOrderStock(command, s.OrderId, [new(s.LineId, bin, 6)])).Single().Id, Is.EqualTo(grant.Id));
        Assert.ThrowsAsync<InvalidOperationException>(() => workflow.AllocateOrderStock(command, s.OrderId, [new(s.LineId, bin, 5)]));
        Assert.That(await s.Stock.Availability(item.Id, bin), Is.EqualTo(new BinStockPosition(10, 6)));
        Assert.That((await workflow.Fulfillment(s.OrderId)).Lines.Single().Allocated, Is.EqualTo(6));
        var other = s.Warehouse.AddBin("OTHER", "Other bin");
        await contexts.OfType<WarehouseDbContext>().Single().SaveChangesAsync();
        Assert.ThrowsAsync<StockBlockedException>(() => s.Stock.Issue(Guid.NewGuid(), item.Id, bin, 5, Date, "Cannot steal grants"));
        Assert.ThrowsAsync<StockBlockedException>(() => s.Stock.Transfer(Guid.NewGuid(), item.Id, bin, other.Id, 5, Date, "Cannot move grants"));
        Assert.ThrowsAsync<StockBlockedException>(() => s.Stock.Adjust(Guid.NewGuid(), item.Id, bin, -5, Date, "Release grants first"));
        var shipmentId = Guid.NewGuid();
        await workflow.ShipOrder(shipmentId, s.OrderId, Date, [new(s.LineId, bin, 2)]);
        await workflow.ShipOrder(shipmentId, s.OrderId, Date, [new(s.LineId, bin, 2)]);
        Assert.That(await s.Stock.Availability(item.Id, bin), Is.EqualTo(new BinStockPosition(8, 4)));
        var release = Guid.NewGuid();
        await workflow.ReleaseOrderStock(release, s.OrderId, [new(grant.Id, 4)], "Demand changed");
        await workflow.ReleaseOrderStock(release, s.OrderId, [new(grant.Id, 4)], "Demand changed");
        Assert.That(await s.Stock.Availability(item.Id, bin), Is.EqualTo(new BinStockPosition(8, 0)));
        var warehouse = contexts.OfType<WarehouseDbContext>().Single();
        Assert.That(await warehouse.AllocationEvents.CountAsync(), Is.EqualTo(2));
        Assert.That(await warehouse.AllocationCommands.CountAsync(), Is.EqualTo(3));
        Assert.ThrowsAsync<OperationBlockedException>(() => workflow.ShipOrder(Guid.NewGuid(), s.OrderId, Date, [new(s.LineId, bin, 1)]));
    }

    [Test, Category("WarehouseAllocation")]
    public async Task Allocation_requires_scheduled_active_owned_bins_and_available_line_quantity()
    {
        var s = await AllocationScenario();
        var demand = await AllocationDemand();
        Assert.ThrowsAsync<OperationBlockedException>(() => workflow.AllocateOrderStock(Guid.NewGuid(), demand.OrderId, [new(demand.LineId, s.Warehouse.DefaultBinId, 1)]));
        var db = contexts.OfType<WarehouseDbContext>().Single();
        var other = new WarehouseFacility("OTHER", "Other facility"); db.Add(other); await db.SaveChangesAsync();
        Assert.ThrowsAsync<OperationBlockedException>(() => workflow.AllocateOrderStock(Guid.NewGuid(), s.OrderId, [new(s.LineId, other.DefaultBinId, 1)]));
        Assert.ThrowsAsync<OperationBlockedException>(() => workflow.AllocateOrderStock(Guid.NewGuid(), s.OrderId, [new(s.LineId, s.Warehouse.DefaultBinId, 11)]));
        Assert.That((await workflow.ExplainAllocation(s.OrderId, [new(s.LineId, s.Warehouse.DefaultBinId, 6)])).Evaluation.Outcome, Is.EqualTo("allocated"));
        Assert.That(await db.AllocationGrants.CountAsync(), Is.Zero, "Preview must not reserve.");
        s.Warehouse.Deactivate(); await db.SaveChangesAsync();
        Assert.ThrowsAsync<OperationBlockedException>(() => workflow.AllocateOrderStock(Guid.NewGuid(), s.OrderId, [new(s.LineId, s.Warehouse.DefaultBinId, 1)]));
    }

    [Test, Category("WarehouseAllocation")]
    public async Task Cancellation_and_warehouse_changes_require_explicit_release_but_date_changes_keep_grants()
    {
        var s = await AllocationScenario();
        var grant = (await workflow.AllocateOrderStock(Guid.NewGuid(), s.OrderId, [new(s.LineId, s.Warehouse.DefaultBinId, 6)])).Single();
        Assert.That((await workflow.CancelOrder(Guid.NewGuid(), s.OrderId, "Cancel")).Outcome, Is.EqualTo("blocked"));
        await workflow.ScheduleOrderLine(Guid.NewGuid(), s.OrderId, s.LineId, s.Warehouse.Id, Date.AddDays(2));
        var db = contexts.OfType<WarehouseDbContext>().Single();
        var other = new WarehouseFacility("OTHER", "Other"); db.Add(other); await db.SaveChangesAsync();
        Assert.ThrowsAsync<OperationBlockedException>(() => workflow.ScheduleOrderLine(Guid.NewGuid(), s.OrderId, s.LineId, other.Id, Date));
        await workflow.ReleaseOrderStock(Guid.NewGuid(), s.OrderId, [new(grant.Id, 6)], "Cancel allocation first");
        await workflow.ScheduleOrderLine(Guid.NewGuid(), s.OrderId, s.LineId, other.Id, Date);
        Assert.That((await workflow.CancelOrder(Guid.NewGuid(), s.OrderId, "Cancel")).Outcome, Is.EqualTo("cancelled"));
    }

    private static async Task<bool> AllocationAttempt(Func<Task> operation)
    {
        try { await operation(); return true; }
        catch (Exception e) when (e is OperationBlockedException or StockBlockedException or InvalidOperationException) { return false; }
    }

    [Test, Category("WarehouseAllocation")]
    public async Task Concurrent_orders_cannot_overallocate_one_bin()
    {
        var s = await AllocationScenario();
        var second = await AllocationDemand();
        await workflow.ScheduleOrderLine(Guid.NewGuid(), second.OrderId, second.LineId, s.Warehouse.Id, Date);
        var results = await Task.WhenAll(
            AllocationAttempt(async () => await workflow.AllocateOrderStock(Guid.NewGuid(), s.OrderId, [new(s.LineId, s.Warehouse.DefaultBinId, 6)])),
            AllocationAttempt(async () => await workflow.AllocateOrderStock(Guid.NewGuid(), second.OrderId, [new(second.LineId, s.Warehouse.DefaultBinId, 6)])));
        Assert.That(results.Count(r => r), Is.EqualTo(1));
        Assert.That(await s.Stock.Availability(item.Id, s.Warehouse.DefaultBinId), Is.EqualTo(new BinStockPosition(10, 6)));
    }

    [Category("WarehouseAllocation")]
    [TestCase(false)]
    [TestCase(true)]
    public async Task Allocation_competes_with_transfers_and_count_corrections_without_overspending(bool adjustment)
    {
        var s = await AllocationScenario();
        var other = s.Warehouse.AddBin("OTHER", "Other bin"); await contexts.OfType<WarehouseDbContext>().Single().SaveChangesAsync();
        var results = await Task.WhenAll(
            AllocationAttempt(async () => await workflow.AllocateOrderStock(Guid.NewGuid(), s.OrderId, [new(s.LineId, s.Warehouse.DefaultBinId, 7)])),
            AllocationAttempt(async () =>
            {
                if (adjustment) await s.Stock.Adjust(Guid.NewGuid(), item.Id, s.Warehouse.DefaultBinId, -7, Date, "Count correction");
                else await s.Stock.Transfer(Guid.NewGuid(), item.Id, s.Warehouse.DefaultBinId, other.Id, 7, Date, "Move unallocated stock");
            }));
        Assert.That(results.Count(r => r), Is.EqualTo(1));
        Assert.That((await s.Stock.Availability(item.Id, s.Warehouse.DefaultBinId)).Unallocated, Is.EqualTo(3));
    }

    [Test, Category("WarehouseAllocation")]
    public async Task Concurrent_release_and_shipment_cannot_spend_one_grant_twice()
    {
        var s = await AllocationScenario();
        var grant = (await workflow.AllocateOrderStock(Guid.NewGuid(), s.OrderId, [new(s.LineId, s.Warehouse.DefaultBinId, 6)])).Single();
        var results = await Task.WhenAll(
            AllocationAttempt(async () => await workflow.ReleaseOrderStock(Guid.NewGuid(), s.OrderId, [new(grant.Id, 6)], "Release")),
            AllocationAttempt(async () => await workflow.ShipOrder(Guid.NewGuid(), s.OrderId, Date, [new(s.LineId, s.Warehouse.DefaultBinId, 6)])));
        Assert.That(results.Count(r => r), Is.EqualTo(1));
        Assert.That((await s.Stock.Availability(item.Id, s.Warehouse.DefaultBinId)).Allocated, Is.Zero);
        Assert.That(await contexts.OfType<WarehouseDbContext>().Single().AllocationEvents.SumAsync(e => e.Quantity), Is.EqualTo(6));
    }

    [Test, Category("WarehouseAllocation")]
    public async Task Allocate_and_ship_rolls_back_grants_events_stock_and_evidence_on_late_failure()
    {
        var s = await AllocationScenario();
        await contexts.OfType<SalesDbContext>().Single().Database.ExecuteSqlRawAsync("""
            CREATE FUNCTION sales.reject_allocated_shipment() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN RAISE EXCEPTION 'injected failure'; END $$;
            CREATE TRIGGER reject_allocated_shipment BEFORE INSERT ON sales.shipments
                FOR EACH ROW EXECUTE FUNCTION sales.reject_allocated_shipment();
            """);
        Assert.ThrowsAsync<DbUpdateException>(() => workflow.AllocateAndShipOrder(Guid.NewGuid(), s.OrderId, Date, [new(s.LineId, s.Warehouse.DefaultBinId, 6)]));
        var db = contexts.OfType<WarehouseDbContext>().Single();
        Assert.That(await db.AllocationGrants.CountAsync(), Is.Zero);
        Assert.That(await db.AllocationEvents.CountAsync(), Is.Zero);
        Assert.That(await db.AllocationCommands.CountAsync(), Is.Zero);
        Assert.That(await s.Stock.OnHand(item.Id, s.Warehouse.DefaultBinId), Is.EqualTo(10));
    }

    [Test, Category("WarehouseAllocation")]
    public async Task Inactive_allocated_stock_can_be_drained_but_cannot_receive_new_grants()
    {
        var s = await AllocationScenario();
        await workflow.AllocateOrderStock(Guid.NewGuid(), s.OrderId, [new(s.LineId, s.Warehouse.DefaultBinId, 6)]);
        var bin = s.Warehouse.Bins.Single();
        var replacement = s.Warehouse.AddBin("NEW", "New default");
        s.Warehouse.ChangeDefaultBin(replacement); bin.Deactivate(s.Warehouse); s.Warehouse.Deactivate();
        await contexts.OfType<WarehouseDbContext>().Single().SaveChangesAsync();
        await workflow.ShipOrder(Guid.NewGuid(), s.OrderId, Date, [new(s.LineId, bin.Id, 2)]);
        Assert.That(await s.Stock.Availability(item.Id, bin.Id), Is.EqualTo(new BinStockPosition(8, 4)));
        Assert.ThrowsAsync<OperationBlockedException>(() => workflow.AllocateOrderStock(Guid.NewGuid(), s.OrderId, [new(s.LineId, bin.Id, 1)]));
    }

    [Test, Category("WarehouseAllocation")]
    public async Task Allocate_and_ship_consumes_its_own_grants_and_is_idempotent()
    {
        var s = await AllocationScenario();
        var binId = s.Warehouse.DefaultBinId;
        var earlier = (await workflow.AllocateOrderStock(Guid.NewGuid(), s.OrderId, [new(s.LineId, binId, 3)])).Single();
        var id = Guid.NewGuid();
        var preview = await workflow.ExplainAllocateAndShip(s.OrderId, Date, [new(s.LineId, binId, 2)]);
        Assert.That(preview.Evaluation.Outcome, Is.EqualTo("shipped"));
        var shipment = await workflow.AllocateAndShipOrder(id, s.OrderId, Date, [new(s.LineId, binId, 2)]);
        Assert.That((await workflow.AllocateAndShipOrder(id, s.OrderId, Date, [new(s.LineId, binId, 2)])).Id, Is.EqualTo(shipment.Id));
        Assert.That(await s.Stock.Availability(item.Id, binId), Is.EqualTo(new BinStockPosition(8, 3)));
        Assert.That((await workflow.OrderAllocations(s.OrderId)).Single().Id, Is.EqualTo(earlier.Id));
        var db = contexts.OfType<WarehouseDbContext>().Single();
        var consumed = await db.AllocationEvents.SingleAsync();
        Assert.That(consumed.GrantId, Is.Not.EqualTo(earlier.Id));
        Assert.That(consumed.StockMovementId, Is.EqualTo(shipment.Lines.Single().StockMovementId));
        Assert.That((await db.AllocationCommands.SingleAsync(c => c.Id == id)).GraphId, Is.EqualTo(preview.GraphId));
        var denied = new SalesAccounting(source, accounts, new FixedTime(), new Actor(), new AllocationDeny("ConsumeAllocation"), eventPublishers: DERP.ApplicationComposition.EventPublisherComposition.Create(new Actor()));
        Assert.ThrowsAsync<UnauthorizedAccessException>(() => denied.AllocateAndShipOrder(id, s.OrderId, Date, [new(s.LineId, binId, 2)]));
    }

    [Test, Category("WarehouseAllocation")]
    public async Task Concurrent_bins_cannot_overallocate_one_sales_line()
    {
        var s = await AllocationScenario();
        var second = s.Warehouse.AddBin("SECOND", "Second bin");
        await contexts.OfType<WarehouseDbContext>().Single().SaveChangesAsync();
        await s.Stock.Receive(Guid.NewGuid(), item.Id, second.Id, 6, Date, "Second bin stock");
        var results = await Task.WhenAll(
            AllocationAttempt(async () => await workflow.AllocateOrderStock(Guid.NewGuid(), s.OrderId, [new(s.LineId, s.Warehouse.DefaultBinId, 6)])),
            AllocationAttempt(async () => await workflow.AllocateOrderStock(Guid.NewGuid(), s.OrderId, [new(s.LineId, second.Id, 6)])));
        Assert.That(results.Count(r => r), Is.EqualTo(1));
        Assert.That((await workflow.OrderAllocations(s.OrderId)).Sum(g => g.Outstanding), Is.EqualTo(6));
    }

    [Category("WarehouseAllocation")]
    [TestCase(false)]
    [TestCase(true)]
    public async Task Bin_transfers_preserve_company_quantity_and_roll_up_each_warehouse_once(bool acrossWarehouses)
    {
        var s = await AllocationScenario();
        var db = contexts.OfType<WarehouseDbContext>().Single();
        var target = s.Warehouse;
        if (acrossWarehouses) { target = new WarehouseFacility("TARGET", "Target warehouse"); db.Add(target); }
        var destination = acrossWarehouses ? target.Bins.Single() : s.Warehouse.AddBin("TARGET", "Target bin");
        await db.SaveChangesAsync();
        await workflow.AllocateOrderStock(Guid.NewGuid(), s.OrderId, [new(s.LineId, s.Warehouse.DefaultBinId, 6)]);
        await s.Stock.Transfer(Guid.NewGuid(), item.Id, s.Warehouse.DefaultBinId, destination.Id, 4, Date, "Move only unallocated units");
        Assert.That(await s.Stock.Availability(item.Id, s.Warehouse.DefaultBinId), Is.EqualTo(new BinStockPosition(6, 6)));
        Assert.That(await s.Stock.Availability(item.Id, destination.Id), Is.EqualTo(new BinStockPosition(4, 0)));
        var totals = await contexts.OfType<StockDbContext>().Single().ByWarehouse().Where(q => q.ItemId == item.Id)
            .ToDictionaryAsync(q => q.WarehouseId, q => q.Quantity);
        Assert.That(totals.Values.Sum(), Is.EqualTo(10));
        Assert.That(totals[s.Warehouse.Id], Is.EqualTo(acrossWarehouses ? 6 : 10));
        if (acrossWarehouses) Assert.That(totals[target.Id], Is.EqualTo(4));
    }

    private sealed class AllocationDeny(string operation) : IOperationAuthorizer
    {
        public Task<bool> IsAllowed(string verb, Guid resourceId, CancellationToken cancellationToken = default) => Task.FromResult(verb != operation);
    }

    [Test, Category("WarehouseAllocation")]
    public async Task Allocation_replay_rechecks_permissions_and_history_is_immutable()
    {
        var s = await AllocationScenario();
        var id = Guid.NewGuid();
        await workflow.AllocateOrderStock(id, s.OrderId, [new(s.LineId, s.Warehouse.DefaultBinId, 6)]);
        var denied = new SalesAccounting(source, accounts, new FixedTime(), new Actor(), new AllocationDeny("AllocateStock"), eventPublishers: DERP.ApplicationComposition.EventPublisherComposition.Create(new Actor()));
        Assert.ThrowsAsync<UnauthorizedAccessException>(() => denied.AllocateOrderStock(id, s.OrderId, [new(s.LineId, s.Warehouse.DefaultBinId, 6)]));
        Assert.That((await denied.ExplainAllocation(s.OrderId, [new(s.LineId, s.Warehouse.DefaultBinId, 1)])).Evaluation.Outcome, Is.EqualTo("denied"));
        var db = contexts.OfType<WarehouseDbContext>().Single();
        Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlRawAsync("UPDATE warehouse.allocation_grants SET quantity=quantity"));
        Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlRawAsync("TRUNCATE warehouse.allocation_events"));
        Assert.That((await workflow.OrderAllocations(s.OrderId)).Single().Outstanding, Is.EqualTo(6));
    }
}
