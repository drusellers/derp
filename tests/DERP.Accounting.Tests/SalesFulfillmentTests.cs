using DERP.Abstractions;
using DERP.Warehouse;
using DERP.Sales;
using DERP.Stock;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

using DERP.OrderToCash;
using DERP.ProcureToPay;

namespace DERP.Accounting.Tests;

public sealed partial class SalesAccountingTests
{
    private async Task<WarehouseFacility> SeedShippingStock(decimal quantity)
    {
        var warehouses = contexts.OfType<WarehouseDbContext>().Single();
        var warehouse = new WarehouseFacility("Shipping warehouse");
        warehouses.Add(warehouse); await warehouses.SaveChangesAsync();
        await new StockOperations(source, new Actor(), new FixedTime(), new AllowOperations(), eventPublishers: DERP.ApplicationComposition.EventPublisherComposition.Create(new Actor()))
            .Receive(Guid.NewGuid(), item.Id, warehouse.DefaultBinId, quantity, Date, "Opening stock");
        await workflow.ScheduleOrderLine(Guid.NewGuid(), order.Id, line.Id, warehouse.Id, Date);
        return warehouse;
    }

    [Test]
    public async Task Partial_shipments_are_idempotent_atomic_and_keep_quantity_lineage_separate_from_billing()
    {
        var warehouse = await SeedShippingStock(2);
        var scheduleId = Guid.NewGuid();
        var scheduled = await workflow.ScheduleOrderLine(scheduleId, order.Id, line.Id, warehouse.Id, Date.AddDays(2));
        Assert.That((await workflow.ScheduleOrderLine(scheduleId, order.Id, line.Id, warehouse.Id, Date.AddDays(2))).Id, Is.EqualTo(scheduled.Id));
        Assert.ThrowsAsync<InvalidOperationException>(async () => await workflow.ScheduleOrderLine(scheduleId, order.Id, line.Id, warehouse.Id, Date.AddDays(3)));
        var preview = await workflow.ExplainAllocateAndShip(order.Id, Date, [new(line.Id, warehouse.DefaultBinId, 1.25m)]);
        Assert.That(preview.Evaluation.Outcome, Is.EqualTo("shipped"));
        Assert.That(await Sales.Shipments.CountAsync(), Is.Zero);
        var id = Guid.NewGuid();
        Assert.ThrowsAsync<ArgumentException>(async () => await workflow.AllocateAndShipOrder(id, order.Id, Date,
            [new(line.Id, warehouse.DefaultBinId, 1.25m)], freightProvider: new string('x', 101)));
        var shipment = await workflow.AllocateAndShipOrder(id, order.Id, Date, [new(line.Id, warehouse.DefaultBinId, 1.25m)], freightProvider: " FedEx ");
        var repeated = await workflow.AllocateAndShipOrder(id, order.Id, Date, [new(line.Id, warehouse.DefaultBinId, 1.2500m)], freightProvider: "FedEx");
        Assert.That(repeated.Id, Is.EqualTo(shipment.Id));
        Assert.That(repeated.FreightProvider, Is.EqualTo("FedEx"));
        Assert.ThrowsAsync<InvalidOperationException>(async () => await workflow.AllocateAndShipOrder(id, order.Id, Date,
            [new(line.Id, warehouse.DefaultBinId, 1.25m)], freightProvider: "UPS"));
        Assert.That(shipment.Lines.Single().StockingUnit, Is.EqualTo("EA"));
        Assert.That(shipment.CreatedBy, Is.EqualTo("accounting-test"));
        Assert.That(await contexts.OfType<StockDbContext>().Single().Movements.CountAsync(), Is.EqualTo(2));
        var fulfillment = await workflow.Fulfillment(order.Id);
        Assert.That(fulfillment.Progress, Is.EqualTo("PartiallyShipped"));
        Assert.That(fulfillment.Shipments.Single().FreightProvider, Is.EqualTo("FedEx"));
        Assert.That(fulfillment.Lines.Single().Remaining, Is.EqualTo(.75m));
        Assert.That((await workflow.OrderLineage(order.Id)).Billing, Is.EqualTo("NotInvoiced"));
        Assert.That(await Gl.JournalEntries.CountAsync(), Is.Zero, "Quantity-only shipments must not invent COGS.");
        var evidence = (await workflow.OrderHistory(order.Id)).Last();
        Assert.That(evidence.EvidenceJson, Does.Contain(shipment.Lines.Single().StockMovementId.ToString()));
        Assert.That(evidence.Evaluation().GraphId, Is.EqualTo(preview.GraphId));
        Assert.ThrowsAsync<OperationBlockedException>(async () => await workflow.AllocateAndShipOrder(Guid.NewGuid(), order.Id, Date, [new(line.Id, warehouse.DefaultBinId, 1)]));
        Assert.That((await workflow.CancelOrder(Guid.NewGuid(), order.Id, "Withdrawn")).Outcome, Is.EqualTo("blocked"));
        await workflow.AllocateAndShipOrder(Guid.NewGuid(), order.Id, Date, [new(line.Id, warehouse.DefaultBinId, .75m)]);
        Assert.That((await workflow.Fulfillment(order.Id)).Progress, Is.EqualTo("FullyShipped"));
        Assert.That((await workflow.CloseOrder(Guid.NewGuid(), order.Id)).Outcome, Is.EqualTo("blocked"), "Billing is independent and still required.");
    }

    [Test]
    public async Task Schedule_updates_do_not_unfreeze_accepted_commercial_content_and_history_retains_old_schedule()
    {
        var warehouse = await SeedShippingStock(2);
        var first = await workflow.ScheduleOrderLine(Guid.NewGuid(), order.Id, line.Id, warehouse.Id, Date.AddDays(2));
        var second = await workflow.ScheduleOrderLine(Guid.NewGuid(), order.Id, line.Id, warehouse.Id, Date.AddDays(5));
        Assert.That(first.EvidenceJson, Does.Contain("2026-10-22"));
        Assert.That(second.EvidenceJson, Does.Contain("2026-10-25"));
        Assert.That((await workflow.Fulfillment(order.Id)).Lines.Single().Schedule!.NeedDate, Is.EqualTo(Date.AddDays(5)));
        Assert.ThrowsAsync<OperationBlockedException>(async () => await workflow.ChangeOrderLine(Guid.NewGuid(), order.Id, line.Id, 4, 50));
        Assert.ThrowsAsync<OperationBlockedException>(async () => await workflow.ScheduleOrderLine(Guid.NewGuid(), order.Id, Guid.NewGuid(), warehouse.Id, Date));
        Assert.ThrowsAsync<OperationBlockedException>(async () => await workflow.ScheduleOrderLine(Guid.NewGuid(), order.Id, line.Id, warehouse.Id, Date.AddDays(-1)));
        Sales.ChangeTracker.Clear();
        var schedule = await Sales.LineSchedules.SingleAsync();
        Sales.Entry(schedule).Property(s => s.NeedDate).CurrentValue = Date.AddDays(10);
        Assert.ThrowsAsync<InvalidOperationException>(async () => await Sales.SaveChangesAsync());
    }

    [Test]
    public async Task Shipment_failure_after_stock_insert_rolls_back_every_effect()
    {
        var warehouse = await SeedShippingStock(2);
        await Sales.Database.ExecuteSqlRawAsync("""
            CREATE FUNCTION sales.reject_shipment() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN RAISE EXCEPTION 'injected shipment failure'; END $$;
            CREATE TRIGGER reject_shipment BEFORE INSERT ON sales.shipments
            FOR EACH ROW EXECUTE FUNCTION sales.reject_shipment();
            """);
        var history = await Sales.Operations.CountAsync();
        Assert.ThrowsAsync<DbUpdateException>(async () => await workflow.AllocateAndShipOrder(Guid.NewGuid(), order.Id, Date, [new(line.Id, warehouse.DefaultBinId, 1)]));
        Assert.That(await Sales.Shipments.CountAsync(), Is.Zero);
        Assert.That(await contexts.OfType<StockDbContext>().Single().Movements.CountAsync(), Is.EqualTo(1));
        Assert.That(await Sales.Operations.CountAsync(), Is.EqualTo(history));
    }

    [Test]
    public async Task Simultaneous_shipments_cannot_overship_and_duplicate_command_retries_post_once()
    {
        var warehouse = await SeedShippingStock(3);
        var id = Guid.NewGuid();
        var duplicate = await Task.WhenAll(workflow.AllocateAndShipOrder(id, order.Id, Date, [new(line.Id, warehouse.DefaultBinId, 1)]),
            workflow.AllocateAndShipOrder(id, order.Id, Date, [new(line.Id, warehouse.DefaultBinId, 1)]));
        Assert.That(duplicate.Select(s => s.Id), Is.All.EqualTo(id));
        var attempts = await Task.WhenAll(Capture(async () => await workflow.AllocateAndShipOrder(Guid.NewGuid(), order.Id, Date, [new(line.Id, warehouse.DefaultBinId, .75m)])),
            Capture(async () => await workflow.AllocateAndShipOrder(Guid.NewGuid(), order.Id, Date, [new(line.Id, warehouse.DefaultBinId, .75m)])));
        Assert.That(attempts.Count(e => e is null), Is.EqualTo(1));
        Assert.That((await workflow.Fulfillment(order.Id)).Lines.Single().Shipped, Is.EqualTo(1.75m));
    }

    [Test]
    public async Task Different_orders_competing_for_same_stock_cannot_overdraw_it()
    {
        var warehouse = await SeedShippingStock(2);
        var secondId = Guid.NewGuid();
        await workflow.CreateOrder(Guid.NewGuid(), secondId, customer.Id, Date);
        await workflow.AddOrderLine(Guid.NewGuid(), secondId, item.Id, 2, 50);
        await workflow.SubmitAndApproveOrder(Guid.NewGuid(), secondId);
        var secondLine = (await workflow.Fulfillment(secondId)).Lines.Single().OrderLineId;
        await workflow.ScheduleOrderLine(Guid.NewGuid(), secondId, secondLine, warehouse.Id, Date);
        var attempts = await Task.WhenAll(Capture(async () => await workflow.AllocateAndShipOrder(Guid.NewGuid(), order.Id, Date, [new(line.Id, warehouse.DefaultBinId, 1.5m)])),
            Capture(async () => await workflow.AllocateAndShipOrder(Guid.NewGuid(), secondId, Date, [new(secondLine, warehouse.DefaultBinId, 1.5m)])));
        Assert.That(attempts.Count(e => e is null), Is.EqualTo(1));
        Assert.That(await new StockOperations(source, new Actor(), new FixedTime(), new AllowOperations(), eventPublishers: DERP.ApplicationComposition.EventPublisherComposition.Create(new Actor())).OnHand(item.Id, warehouse.DefaultBinId), Is.EqualTo(.5m));
    }

    [Test]
    public async Task Authorization_applies_to_execution_retries_and_previews_and_posted_shipments_are_retained()
    {
        var warehouse = await SeedShippingStock(2);
        var id = Guid.NewGuid();
        await workflow.AllocateAndShipOrder(id, order.Id, Date, [new(line.Id, warehouse.DefaultBinId, 1)]);
        var denied = new SalesAccounting(source, accounts, new FixedTime(), new Actor(), new DenyIssue(), eventPublishers: DERP.ApplicationComposition.EventPublisherComposition.Create(new Actor()));
        Assert.ThrowsAsync<UnauthorizedAccessException>(async () => await denied.AllocateAndShipOrder(id, order.Id, Date, [new(line.Id, warehouse.DefaultBinId, 1)]));
        Assert.That((await denied.ExplainAllocateAndShip(order.Id, Date, [new(line.Id, warehouse.DefaultBinId, 1)])).Evaluation.Outcome, Is.EqualTo("denied"));
        Assert.ThrowsAsync<PostgresException>(async () => await Sales.Database.ExecuteSqlRawAsync("UPDATE sales.shipments SET shipment_date = shipment_date"));
        Assert.ThrowsAsync<PostgresException>(async () => await Sales.Database.ExecuteSqlRawAsync("DELETE FROM sales.shipment_lines"));
        Assert.ThrowsAsync<PostgresException>(async () => await Sales.Database.ExecuteSqlRawAsync("TRUNCATE sales.shipment_lines"));
    }
    [Test]
    public async Task Selected_lines_sharing_item_and_warehouse_cannot_each_reuse_the_same_stock()
    {
        var warehouse = await SeedShippingStock(2);
        var id = Guid.NewGuid();
        await workflow.CreateOrder(Guid.NewGuid(), id, customer.Id, Date);
        await workflow.AddOrderLine(Guid.NewGuid(), id, item.Id, 2, 50);
        await workflow.AddOrderLine(Guid.NewGuid(), id, item.Id, 2, 50);
        await workflow.SubmitAndApproveOrder(Guid.NewGuid(), id);
        var selected = (await workflow.Fulfillment(id)).Lines.Select(l => new ShippingSelection(l.OrderLineId, warehouse.DefaultBinId, 1.5m)).ToArray();
        Assert.That((await workflow.ExplainAllocateAndShip(id, Date, selected)).Evaluation.Outcome, Is.EqualTo("blocked"));
        Assert.ThrowsAsync<OperationBlockedException>(async () => await workflow.AllocateAndShipOrder(Guid.NewGuid(), id, Date, selected));
        Assert.That(await Sales.Shipments.CountAsync(), Is.Zero);
    }

    [Test]
    public async Task Scheduling_previews_are_read_only_and_use_the_same_executable_graph()
    {
        var warehouse = await SeedShippingStock(2);
        var preview = await workflow.ExplainOrderLineSchedule(order.Id, line.Id, warehouse.Id, Date.AddDays(3));
        Assert.That(preview.Evaluation.Outcome, Is.EqualTo("scheduled"));
        Assert.That((await Sales.LineSchedules.AsNoTracking().SingleAsync()).NeedDate, Is.EqualTo(Date));
        var actual = await workflow.ScheduleOrderLine(Guid.NewGuid(), order.Id, line.Id, warehouse.Id, Date.AddDays(3));
        Assert.That(actual.Evaluation().Steps, Is.EqualTo(preview.Evaluation.Steps));
        Assert.That(SalesAccounting.OperationGraph("CloseOrder", 1).Nodes.Any(n => n.Id == "fulfillment"), Is.False);
        Assert.That(SalesAccounting.OperationGraph("CloseOrder").Version, Is.EqualTo(2));
    }

    [Test]
    public async Task Fulfillment_migration_down_up_does_not_invent_legacy_schedules_or_shipments()
    {
        var migrator = Sales.GetService<IMigrator>();
        // Roll back dependent WMS dispatch and invoice tax FKs before changing Sales; never use CASCADE.
        var wms = contexts.OfType<DERP.WarehouseManagement.WarehouseManagementDbContext>().Single();
        await wms.GetService<IMigrator>().MigrateAsync("0");
        var rmMigrator = Rm.GetService<IMigrator>();
        await rmMigrator.MigrateAsync(Rm.Database.GetMigrations().Single(m => m.EndsWith("_InvoiceCancellation")));
        var prior = Sales.Database.GetMigrations().Single(m => m.EndsWith("_OrderLifecycle"));
        await migrator.MigrateAsync(prior);
        await migrator.MigrateAsync();
        await rmMigrator.MigrateAsync();
        await wms.GetService<IMigrator>().MigrateAsync();
        Assert.That(await Sales.LineSchedules.CountAsync(), Is.Zero);
        Assert.That(await Sales.Shipments.CountAsync(), Is.Zero);
        Assert.That(await Sales.SalesOrders.CountAsync(), Is.EqualTo(1));
        Assert.ThrowsAsync<PostgresException>(async () => await Sales.Database.ExecuteSqlRawAsync("DELETE FROM sales.shipment_lines"));
    }

    private sealed class DenyIssue : IOperationAuthorizer
    {
        public Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken cancellationToken = default) => Task.FromResult(operation != "Issue");
    }
}
