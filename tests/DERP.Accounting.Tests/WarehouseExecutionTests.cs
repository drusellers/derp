using DERP.Abstractions;
using DERP.OrderToCash;
using DERP.Stock;
using DERP.Warehouse;
using DERP.WarehouseManagement;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DERP.Accounting.Tests;

public sealed partial class SalesAccountingTests
{
    private WarehouseExecutionOperations WarehouseWork(IOperationAuthorizer? permissions = null) =>
        new(source, new Actor(), new FixedTime(), permissions ?? new AllowOperations(), workflow, DERP.ApplicationComposition.EventPublisherComposition.Create(new Actor()));

    private async Task<(WarehouseExecutionOperations Work, OutboundShipment Shipment, StockOperations Stock, Guid Source, Guid Staging)> PickScenario(bool picking = true, bool packing = true)
    {
        var scenario = await AllocationScenario();
        var db = contexts.OfType<WarehouseDbContext>().Single();
        var staging = scenario.Warehouse.AddBin("STAGE", "Outbound staging"); await db.SaveChangesAsync();
        var grant = (await workflow.AllocateOrderStock(Guid.NewGuid(), scenario.OrderId, [new(scenario.LineId, scenario.Warehouse.DefaultBinId, 6)])).Single();
        var work = WarehouseWork();
        var shipment = await work.Create(Guid.NewGuid(), Guid.NewGuid(), scenario.OrderId, scenario.Warehouse.Id,
            [new(grant.Id, 6)], picking, packing, picking ? staging.Id : null);
        return (work, shipment, scenario.Stock, scenario.Warehouse.DefaultBinId, staging.Id);
    }

    private async Task<OutboundShipment> StartPicking(WarehouseExecutionOperations work, OutboundShipment shipment)
    {
        shipment = await work.Release(Guid.NewGuid(), shipment.Id, shipment.Version);
        shipment = await work.Claim(Guid.NewGuid(), shipment.Id, shipment.Version);
        return await work.Start(Guid.NewGuid(), shipment.Id, shipment.Version);
    }
    private async Task<OutboundShipment> PickQuantity(WarehouseExecutionOperations work, OutboundShipment shipment, decimal quantity,
        PickConfirmationKind kind = PickConfirmationKind.Pick)
    {
        var detail = await work.Inspect(shipment.Id);
        var bin = kind == PickConfirmationKind.Unpick ? shipment.StagingBinId : shipment.Lines.Single().SourceBinId;
        var grant = detail.Allocations.First(g => g.BinId == bin && g.Outstanding >= quantity);
        return await work.ConfirmPick(Guid.NewGuid(), shipment.Id, shipment.Version, shipment.Lines.Single().Id, grant.Id, kind, quantity, Date, "Warehouse confirmation");
    }
    private async Task<OutboundShipment> PackAll(WarehouseExecutionOperations work, OutboundShipment shipment, decimal quantity)
    {
        var carton = Guid.NewGuid();
        shipment = await work.AddCarton(Guid.NewGuid(), shipment.Id, shipment.Version, carton, "CARTON-1");
        shipment = await work.Pack(Guid.NewGuid(), shipment.Id, shipment.Version, carton, shipment.Lines.Single().Id, quantity);
        return await work.CloseCarton(Guid.NewGuid(), shipment.Id, shipment.Version, carton, true);
    }

    [Test, Category("WarehouseExecution")]
    public async Task Pick_pack_dispatch_preserves_quantity_and_protection_until_atomic_dispatch()
    {
        var s = await PickScenario();
        var shipment = await StartPicking(s.Work, s.Shipment);
        Assert.That((await s.Work.WorkQueue(shipment.WarehouseId)).Single().Status, Is.EqualTo(PickWorkStatus.InProgress));
        shipment = await PickQuantity(s.Work, shipment, 6);
        Assert.That(await s.Stock.Availability(item.Id, s.Source), Is.EqualTo(new BinStockPosition(4, 0)));
        Assert.That(await s.Stock.Availability(item.Id, s.Staging), Is.EqualTo(new BinStockPosition(6, 6)));
        Assert.That((await workflow.Fulfillment(shipment.OrderId)).Lines.Single().Shipped, Is.Zero);
        Assert.ThrowsAsync<StockBlockedException>(() => s.Stock.Issue(Guid.NewGuid(), item.Id, s.Staging, 1, Date, "Cannot steal staged stock"));
        Assert.ThrowsAsync<OperationBlockedException>(() => workflow.ShipOrder(Guid.NewGuid(), shipment.OrderId, Date,
            [new(shipment.Lines.Single().OrderLineId, s.Staging, 1)]));
        shipment = await PackAll(s.Work, shipment, 6);
        shipment = await s.Work.Ready(Guid.NewGuid(), shipment.Id, shipment.Version);
        Assert.That((await s.Work.WorkQueue(shipment.WarehouseId)), Is.Empty);
        var command = Guid.NewGuid(); var version = shipment.Version;
        shipment = await s.Work.Dispatch(command, shipment.Id, version, Date);
        var replay = await s.Work.Dispatch(command, shipment.Id, version, Date);
        Assert.That(replay.DispatchId, Is.EqualTo(command));
        Assert.That(await s.Stock.Availability(item.Id, s.Staging), Is.EqualTo(new BinStockPosition(0, 0)));
        Assert.That((await workflow.Fulfillment(shipment.OrderId)).Lines.Single().Shipped, Is.EqualTo(6));
        Assert.That(shipment.Cartons.Single().Contents.Single().Quantity, Is.EqualTo(6));
        Assert.That(await Gl.JournalEntries.CountAsync(), Is.Zero, "Picking, packing and quantity dispatch do not invoice or imply COGS.");
        Assert.ThrowsAsync<InvalidOperationException>(() => s.Work.Cancel(Guid.NewGuid(), shipment.Id, shipment.Version, "Cannot edit dispatch"));
        await using var connection = await source.OpenConnectionAsync();
        foreach (var sql in new[] { "UPDATE wms.pick_confirmations SET reason='changed'", "DELETE FROM wms.commands", "UPDATE wms.carton_contents SET quantity=1", "UPDATE wms.outbound_shipments SET status=0" })
        {
            await using var change = new NpgsqlCommand(sql, connection);
            Assert.ThrowsAsync<PostgresException>(async () => await change.ExecuteNonQueryAsync());
        }
    }

    [Test, Category("WarehouseExecution")]
    public async Task Partial_picks_and_explicit_shortages_ship_only_confirmed_goods_and_retain_remaining_demand()
    {
        var s = await PickScenario(packing: false);
        var shipment = await StartPicking(s.Work, s.Shipment);
        shipment = await PickQuantity(s.Work, shipment, 4);
        Assert.ThrowsAsync<InvalidOperationException>(() => s.Work.Ready(Guid.NewGuid(), shipment.Id, shipment.Version));
        shipment = await PickQuantity(s.Work, shipment, 2, PickConfirmationKind.Short);
        shipment = await s.Work.Ready(Guid.NewGuid(), shipment.Id, shipment.Version);
        shipment = await s.Work.Dispatch(Guid.NewGuid(), shipment.Id, shipment.Version, Date);
        var fulfillment = (await workflow.Fulfillment(shipment.OrderId)).Lines.Single();
        Assert.That(fulfillment.Shipped, Is.EqualTo(4));
        Assert.That(fulfillment.Allocated, Is.EqualTo(2), "Shorted work returns its allocation to demand, not to free stock.");
        Assert.That(await s.Stock.Availability(item.Id, s.Source), Is.EqualTo(new BinStockPosition(6, 2)));
        var detail = await s.Work.Inspect(shipment.Id);
        Assert.That(detail.Confirmations.Select(c => c.Kind), Is.EquivalentTo(new[] { PickConfirmationKind.Pick, PickConfirmationKind.Short }));
    }

    [Test, Category("WarehouseExecution")]
    public async Task Unpack_unpick_and_cancel_return_stock_and_reservations_without_erasing_history()
    {
        var s = await PickScenario();
        var shipment = await StartPicking(s.Work, s.Shipment);
        shipment = await PickQuantity(s.Work, shipment, 6);
        shipment = await PackAll(s.Work, shipment, 6);
        Assert.ThrowsAsync<InvalidOperationException>(() => PickQuantity(s.Work, shipment, 6, PickConfirmationKind.Unpick));
        Assert.ThrowsAsync<InvalidOperationException>(() => s.Work.Cancel(Guid.NewGuid(), shipment.Id, shipment.Version, "Change plan"));
        var carton = shipment.Cartons.Single();
        shipment = await s.Work.CloseCarton(Guid.NewGuid(), shipment.Id, shipment.Version, carton.Id, false);
        shipment = await s.Work.Pack(Guid.NewGuid(), shipment.Id, shipment.Version, carton.Id, shipment.Lines.Single().Id, 0);
        shipment = await PickQuantity(s.Work, shipment, 6, PickConfirmationKind.Unpick);
        shipment = await s.Work.Cancel(Guid.NewGuid(), shipment.Id, shipment.Version, "Return work to demand");
        Assert.That(shipment.Status, Is.EqualTo(OutboundStatus.Cancelled));
        Assert.That(await s.Stock.Availability(item.Id, s.Source), Is.EqualTo(new BinStockPosition(10, 6)));
        Assert.That(await s.Stock.Availability(item.Id, s.Staging), Is.EqualTo(new BinStockPosition(0, 0)));
        Assert.That((await s.Work.Inspect(shipment.Id)).Confirmations.Count, Is.EqualTo(2));
        Assert.That((await workflow.OrderAllocations(shipment.OrderId)).All(g => g.WorkId is null), Is.True);
    }

    [Test, Category("WarehouseExecution")]
    public async Task Duplicate_scans_are_idempotent_changed_requests_and_concurrent_stale_confirmations_are_rejected()
    {
        var s = await PickScenario(packing: false);
        var shipment = await StartPicking(s.Work, s.Shipment);
        var grant = (await s.Work.Inspect(shipment.Id)).Allocations.Single();
        var command = Guid.NewGuid(); var version = shipment.Version; var lineId = shipment.Lines.Single().Id;
        shipment = await s.Work.ConfirmPick(command, shipment.Id, version, lineId, grant.Id, PickConfirmationKind.Pick, 2, Date, "Scan");
        await s.Work.ConfirmPick(command, shipment.Id, version, lineId, grant.Id, PickConfirmationKind.Pick, 2.0000m, Date, "Scan");
        Assert.ThrowsAsync<InvalidOperationException>(() => s.Work.ConfirmPick(command, shipment.Id, version, lineId, grant.Id, PickConfirmationKind.Pick, 3, Date, "Scan"));
        async Task<bool> Confirm()
        {
            try { await s.Work.ConfirmPick(Guid.NewGuid(), shipment.Id, shipment.Version, lineId, grant.Id, PickConfirmationKind.Pick, 3, Date, "Concurrent scan"); return true; }
            catch (DbUpdateConcurrencyException) { return false; }
        }
        Assert.That((await Task.WhenAll(Confirm(), Confirm())).Count(ok => ok), Is.EqualTo(1));
        Assert.That(await s.Stock.Availability(item.Id, s.Staging), Is.EqualTo(new BinStockPosition(5, 5)));
        Assert.That((await s.Work.Inspect(shipment.Id)).Confirmations.Count, Is.EqualTo(2));
    }

    [TestCase(false, true), TestCase(true, false), Category("WarehouseExecution")]
    public async Task Independent_picking_and_packing_policies_block_direct_shipping_without_imposing_a_level(bool picking, bool packing)
    {
        var s = await AllocationScenario(); var work = WarehouseWork();
        var warehouse = await work.SetPolicy(Guid.NewGuid(), s.Warehouse.Id, s.Warehouse.Version, picking, packing);
        Assert.ThrowsAsync<OperationBlockedException>(() => workflow.AllocateAndShipOrder(Guid.NewGuid(), s.OrderId, Date, [new(s.LineId, s.Warehouse.DefaultBinId, 1)]));
        var blocked = await workflow.ExplainAllocateAndShip(s.OrderId, Date, [new(s.LineId, s.Warehouse.DefaultBinId, 1)]);
        Assert.That(blocked.Evaluation.Outcome, Is.EqualTo("blocked"));
        Assert.That(blocked.Evaluation.Steps.Single(step => step.Id == "execution").State, Is.EqualTo(DecisionState.Failed));
        Assert.That(SalesAccounting.OperationGraph("ShipOrder", 3).Nodes.Any(node => node.Id == "execution"), Is.False);
        Assert.That(SalesAccounting.OperationGraph("AllocateAndShip", 1).Nodes.Any(node => node.Id == "execution"), Is.False);
        if (picking) return;
        var grant = (await workflow.AllocateOrderStock(Guid.NewGuid(), s.OrderId, [new(s.LineId, s.Warehouse.DefaultBinId, 3)])).Single();
        var shipment = await work.Create(Guid.NewGuid(), Guid.NewGuid(), s.OrderId, s.Warehouse.Id, [new(grant.Id, 3)], false, false, null);
        Assert.That(shipment.PackingRequired, Is.True); Assert.That(shipment.PickingRequired, Is.False);
        shipment = await work.Release(Guid.NewGuid(), shipment.Id, shipment.Version);
        Assert.ThrowsAsync<InvalidOperationException>(() => work.Ready(Guid.NewGuid(), shipment.Id, shipment.Version));
        shipment = await PackAll(work, shipment, 3);
        shipment = await work.Ready(Guid.NewGuid(), shipment.Id, shipment.Version);
        await work.Dispatch(Guid.NewGuid(), shipment.Id, shipment.Version, Date);
        Assert.That(await s.Stock.OnHand(item.Id, s.Warehouse.DefaultBinId), Is.EqualTo(7));
    }

    [Test, Category("WarehouseExecution")]
    public async Task Overpacking_wrong_grants_and_denied_commands_roll_back_without_changing_stock_or_work()
    {
        var s = await PickScenario();
        var shipment = await StartPicking(s.Work, s.Shipment);
        var detail = await s.Work.Inspect(shipment.Id);
        Assert.ThrowsAsync<InvalidOperationException>(() => workflow.ReleaseOrderStock(Guid.NewGuid(), shipment.OrderId,
            [new(detail.Allocations.Single().Id, 1)], "Cannot release claimed work"));
        var carton = Guid.NewGuid(); shipment = await s.Work.AddCarton(Guid.NewGuid(), shipment.Id, shipment.Version, carton, "BOX");
        Assert.ThrowsAsync<InvalidOperationException>(() => s.Work.Pack(Guid.NewGuid(), shipment.Id, shipment.Version, carton, shipment.Lines.Single().Id, 1));
        var denied = WarehouseWork(new DenyWarehouseWork());
        Assert.ThrowsAsync<UnauthorizedAccessException>(() => denied.Ready(Guid.NewGuid(), shipment.Id, shipment.Version));
        Assert.ThrowsAsync<UnauthorizedAccessException>(() => denied.Get(shipment.Id));
        Assert.That((await s.Work.Get(shipment.Id)).Version, Is.EqualTo(shipment.Version));
        Assert.That((await s.Work.Get(shipment.Id)).Cartons.Single().Contents, Is.Empty);
        Assert.That(await s.Stock.Availability(item.Id, s.Source), Is.EqualTo(new BinStockPosition(10, 6)));
    }

    [Test, Category("WarehouseExecution")]
    public async Task Dispatch_rechecks_credit_and_new_execution_requirements_without_losing_protected_stock()
    {
        var s = await PickScenario(packing: false);
        var shipment = await StartPicking(s.Work, s.Shipment);
        shipment = await PickQuantity(s.Work, shipment, 6);
        shipment = await s.Work.Ready(Guid.NewGuid(), shipment.Id, shipment.Version);
        await CustomerPolicy("NET30", 0);
        Assert.ThrowsAsync<OperationBlockedException>(() => s.Work.Dispatch(Guid.NewGuid(), shipment.Id, shipment.Version, Date));
        Assert.That((await s.Work.Get(shipment.Id)).Status, Is.EqualTo(OutboundStatus.Ready));
        Assert.That(await s.Stock.Availability(item.Id, s.Staging), Is.EqualTo(new BinStockPosition(6, 6)));
        await CustomerPolicy("NET30", 1000000);
        var warehouse = await contexts.OfType<WarehouseDbContext>().Single().Warehouses.AsNoTracking().SingleAsync(w => w.Id == shipment.WarehouseId);
        await s.Work.SetPolicy(Guid.NewGuid(), warehouse.Id, warehouse.Version, true, true);
        Assert.ThrowsAsync<InvalidOperationException>(() => s.Work.Dispatch(Guid.NewGuid(), shipment.Id, shipment.Version, Date));
        Assert.That(await contexts.OfType<DERP.Sales.SalesDbContext>().Single().Shipments.CountAsync(), Is.Zero);
    }

    [Test, Category("WarehouseExecution")]
    public async Task Split_source_bin_work_consolidates_in_staging_and_cartons_without_double_shipping()
    {
        var s = await AllocationScenario();
        var db = contexts.OfType<WarehouseDbContext>().Single();
        var second = s.Warehouse.AddBin("SECOND", "Second source");
        var staging = s.Warehouse.AddBin("STAGE", "Outbound staging");
        await db.SaveChangesAsync();
        await s.Stock.Transfer(Guid.NewGuid(), item.Id, s.Warehouse.DefaultBinId, second.Id, 4, Date, "Split opening stock");
        var grants = await workflow.AllocateOrderStock(Guid.NewGuid(), s.OrderId,
            [new(s.LineId, s.Warehouse.DefaultBinId, 2), new(s.LineId, second.Id, 4)]);
        var work = WarehouseWork();
        var shipment = await work.Create(Guid.NewGuid(), Guid.NewGuid(), s.OrderId, s.Warehouse.Id,
            grants.Select(g => new WorkAllocation(g.Id, g.Quantity)).ToArray(), true, true, staging.Id);
        shipment = await StartPicking(work, shipment);
        foreach (var sourceLine in shipment.Lines.ToArray())
        {
            var grant = (await work.Inspect(shipment.Id)).Allocations.Single(g => g.BinId == sourceLine.SourceBinId);
            shipment = await work.ConfirmPick(Guid.NewGuid(), shipment.Id, shipment.Version, sourceLine.Id, grant.Id,
                PickConfirmationKind.Pick, sourceLine.Planned, Date, "Pick split bin");
        }
        var carton = Guid.NewGuid(); shipment = await work.AddCarton(Guid.NewGuid(), shipment.Id, shipment.Version, carton, "CONSOLIDATED");
        foreach (var sourceLine in shipment.Lines.ToArray())
            shipment = await work.Pack(Guid.NewGuid(), shipment.Id, shipment.Version, carton, sourceLine.Id, sourceLine.Planned);
        shipment = await work.CloseCarton(Guid.NewGuid(), shipment.Id, shipment.Version, carton, true);
        shipment = await work.Ready(Guid.NewGuid(), shipment.Id, shipment.Version);
        await work.Dispatch(Guid.NewGuid(), shipment.Id, shipment.Version, Date);
        Assert.That((await workflow.Fulfillment(s.OrderId)).Lines.Single().Shipped, Is.EqualTo(6));
        Assert.That(await s.Stock.Availability(item.Id, staging.Id), Is.EqualTo(new BinStockPosition(0, 0)));
        Assert.That(shipment.Cartons.Single().Contents.Sum(c => c.Quantity), Is.EqualTo(6));
    }

    [Test, Category("WarehouseExecution")]
    public async Task Confirmation_evidence_failure_rolls_back_stock_transfer_and_reservation_relocation()
    {
        var s = await PickScenario(packing: false);
        var shipment = await StartPicking(s.Work, s.Shipment);
        await using var connection = await source.OpenConnectionAsync();
        await using (var install = new NpgsqlCommand("""
            CREATE FUNCTION wms.reject_pick_receipt() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN IF NEW.operation='ConfirmPick' THEN RAISE EXCEPTION 'Injected evidence failure'; END IF; RETURN NEW; END $$;
            CREATE TRIGGER reject_pick_receipt BEFORE INSERT ON wms.commands FOR EACH ROW EXECUTE FUNCTION wms.reject_pick_receipt();
            """, connection)) await install.ExecuteNonQueryAsync();
        Assert.ThrowsAsync<DbUpdateException>(() => PickQuantity(s.Work, shipment, 6));
        Assert.That(await s.Stock.Availability(item.Id, s.Source), Is.EqualTo(new BinStockPosition(10, 6)));
        Assert.That(await s.Stock.Availability(item.Id, s.Staging), Is.EqualTo(new BinStockPosition(0, 0)));
        Assert.That((await s.Work.Inspect(shipment.Id)).Confirmations, Is.Empty);
        Assert.That((await s.Work.Get(shipment.Id)).Version, Is.EqualTo(shipment.Version));
    }

    private sealed class DenyWarehouseWork : IOperationAuthorizer
    { public Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken ct = default) => Task.FromResult(false); }
}
