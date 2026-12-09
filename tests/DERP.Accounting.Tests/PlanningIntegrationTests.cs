using DERP.Abstractions;
using DERP.Customers;
using DERP.GL;
using DERP.Warehouse;
using DERP.Planning;
using DERP.Purchasing;
using DERP.Sales;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

using DERP.OrderToCash;
using DERP.ProcureToPay;

namespace DERP.Accounting.Tests;

public sealed partial class PurchasingAccountingTests
{
    private PlanningOperations Planner(IOperationAuthorizer? permissions = null) => new(source, new FixedTime(), permissions ?? new Allow());

    private async Task<(SalesAccounting Workflow, Guid OrderId, Guid LineId)> Demand(decimal quantity, int needDays = 3, bool schedule = true)
    {
        var customers = contexts.OfType<CustomersDbContext>().Single();
        var customer = new Customer("Planning customer"); customers.Add(customer); await customers.SaveChangesAsync();
        // Shipping/planning never reads these accounting accounts; accounting remains independently configured.
        var sales = new SalesAccounting(source, new AccountingAccounts(Guid.NewGuid(), Guid.NewGuid(), accounts.Cash), new FixedTime(), new Actor("purchase-test"), new Allow(), eventPublishers: DERP.ApplicationComposition.EventPublisherComposition.Create(new Actor("purchase-test")));
        await sales.SetCustomerFinancialSettings(customer.Id, "NET30", 1000000,
            (await sales.GetCustomerFinancialSettings(customer.Id))!.Version);
        var id = Guid.NewGuid();
        await sales.CreateOrder(Guid.NewGuid(), id, customer.Id, Date);
        await sales.AddOrderLine(Guid.NewGuid(), id, item.Id, quantity, 10);
        await sales.SubmitAndApproveOrder(Guid.NewGuid(), id);
        var line = (await sales.Fulfillment(id)).Lines.Single().OrderLineId;
        if (schedule) await sales.ScheduleOrderLine(Guid.NewGuid(), id, line, warehouse.Id, Date.AddDays(needDays));
        return (sales, id, line);
    }

    [Test]
    public async Task Supplier_setup_enlists_in_caller_transaction_and_rolls_back_without_weakening_guards()
    {
        await using var connection = await source.OpenConnectionAsync();
        await using (var transaction = await connection.BeginTransactionAsync())
        {
            var setup = new SupplierItemSetup(new FixedTime(), new Actor("batch"), new Allow());
            var rows = await setup.SetInTransaction(transaction, [new(vendor.Id, item.Id, 5, 5m, "SUP-ITEM")]);
            Assert.That(rows.Single().ModifiedBy, Is.EqualTo("batch"));
            Assert.That((await setup.SetInTransaction(transaction, [new(vendor.Id, item.Id, 5, 5m, "SUP-ITEM")])).Single().Version,
                Is.EqualTo(rows.Single().Version), "Unchanged batches do not rewrite audit/version.");
            Assert.ThrowsAsync<UnauthorizedAccessException>(async () =>
                await new SupplierItemSetup(new FixedTime(), new Actor("batch"), new Deny("SetSupplierItem"))
                    .SetInTransaction(transaction, [new(vendor.Id, item.Id, 6, 5m, "SUP-ITEM")]));
            await transaction.RollbackAsync();
        }
        Assert.That((await Po.SupplierItems.AsNoTracking().SingleAsync()).LeadTimeDays, Is.Zero);
        await workflow.SetSupplierItem(vendor.Id, item.Id, 3, 5m, "SUP-ITEM");
        var row = await Po.SupplierItems.SingleAsync();
        Po.Entry(row).Property(l => l.LeadTimeDays).CurrentValue = 6;
        Assert.ThrowsAsync<InvalidOperationException>(async () => await Po.SaveChangesAsync());
    }

    [Test]
    public async Task Supplier_item_inquiry_is_bounded_authorized_and_retains_inactive_vendor_visibility()
    {
        await workflow.SetSupplierItem(vendor.Id, item.Id, 3, 5m, "SUP-ITEM");
        await workflow.SetSupplierItem(vendor.Id, item.Id, 7, 5m, "SUP-ITEM");
        var rows = await workflow.SupplierItems(item.Id);
        Assert.That(rows.Count, Is.EqualTo(1));
        Assert.That(rows[0].LeadTimeDays, Is.EqualTo(7));
        Assert.That(rows[0].VendorNumber, Is.EqualTo(vendor.Number));
        Assert.That(rows[0].VendorIsActive, Is.True);
        Assert.That(await workflow.SupplierItems(item.Id, 1, 1), Is.Empty);
        Assert.ThrowsAsync<ArgumentException>(async () => await workflow.SupplierItems(item.Id, 0));
        Assert.ThrowsAsync<UnauthorizedAccessException>(async () => await Make(new Deny("ReadSupplierItems")).SupplierItems(item.Id));
        Assert.ThrowsAsync<UnauthorizedAccessException>(async () => await Make(new Deny("ReadVendor")).SupplierItems(item.Id));
        vendor.Deactivate(); await contexts.OfType<DERP.Vendors.VendorsDbContext>().Single().SaveChangesAsync();
        Assert.That((await workflow.SupplierItems(item.Id)).Single().VendorIsActive, Is.False);
        Assert.ThrowsAsync<InvalidOperationException>(async () => await workflow.SetSupplierItem(vendor.Id, item.Id, 1, 5m, "SUP-ITEM"));
    }

    [Test]
    public async Task Preview_combines_sales_orders_net_receipts_and_shipments_without_writes_or_duplicate_supply()
    {
        await workflow.SetSupplierItem(vendor.Id, item.Id, 2, 5m, "SUP-ITEM");
        await workflow.SchedulePurchaseOrderLine(Guid.NewGuid(), order.Id, lineId, warehouse.Id, Date.AddDays(2));
        await Receive(4);
        var first = await Demand(8, 3);
        await Demand(7, 4);
        var historyCount = await Po.Operations.CountAsync();
        var journals = await Gl.JournalEntries.CountAsync();
        var preview = await Planner().PreviewShortages(item.Id, warehouse.Id, Date);
        Assert.That(preview.IsComplete, Is.True);
        Assert.That(preview.OnHand, Is.EqualTo(4));
        Assert.That(preview.Supply.Single(s => s.Kind == PlanningSupplyKind.PurchaseOrderLine).Quantity, Is.EqualTo(6));
        Assert.That(preview.Calculation.Demand.Select(d => d.Shortage), Is.EqualTo(new[] { 0m, 5m }));
        Assert.That(preview.Calculation.Demand.Last().Purchasing.Single().OrderBy, Is.EqualTo(Date.AddDays(2)));
        Assert.That(await Po.Operations.CountAsync(), Is.EqualTo(historyCount));
        Assert.That(await Gl.JournalEntries.CountAsync(), Is.EqualTo(journals));
        await first.Workflow.AllocateAndShipOrder(Guid.NewGuid(), first.OrderId, Date, [new(first.LineId, warehouse.DefaultBinId, 2)]);
        var after = await Planner().PreviewShortages(item.Id, warehouse.Id, Date);
        Assert.That(after.OnHand, Is.EqualTo(2));
        Assert.That(after.Calculation.Demand.Sum(d => d.Demand.Quantity), Is.EqualTo(13));
        Assert.That(after.Calculation.TotalShortage, Is.EqualTo(5));
        Assert.That(after.StockEvidence.Count, Is.EqualTo(2));
        Assert.That((await Planner().PreviewShortages(item.Id, warehouse.Id, Date)).Calculation.TotalShortage, Is.EqualTo(5));
    }

    [Test]
    public async Task Unscheduled_legacy_demand_and_supply_are_visible_not_invented_or_silently_counted()
    {
        var demand = await Demand(12, schedule: false);
        var preview = await Planner().PreviewShortages(item.Id, warehouse.Id, Date);
        Assert.That(preview.IsComplete, Is.False);
        Assert.That(preview.Issues.Select(i => i.Code), Is.EquivalentTo(new[] { "UnscheduledDemand", "UnscheduledSupply" }));
        Assert.That(preview.Calculation.Demand, Is.Empty);
        await demand.Workflow.ScheduleOrderLine(Guid.NewGuid(), demand.OrderId, demand.LineId, warehouse.Id, Date.AddDays(3));
        var next = await Planner().PreviewShortages(item.Id, warehouse.Id, Date);
        Assert.That(next.Calculation.TotalShortage, Is.EqualTo(12));
        Assert.That(next.Issues.Any(i => i.Code == "NoEligibleSupplier"), Is.False, "The purchasing fixture now maintains a valid supplier link.");
    }

    [Test]
    public async Task Rescheduling_receipts_changes_time_phased_coverage_and_cancellation_removes_demand()
    {
        var demand = await Demand(8, 1);
        await workflow.SetSupplierItem(vendor.Id, item.Id, 3, 5m, "SUP-ITEM");
        var id = Guid.NewGuid();
        var record = await workflow.SchedulePurchaseOrderLine(id, order.Id, lineId, warehouse.Id, Date.AddDays(3));
        Assert.That((await workflow.SchedulePurchaseOrderLine(id, order.Id, lineId, warehouse.Id, Date.AddDays(3))).Id, Is.EqualTo(record.Id));
        Assert.That(record.Evaluation().Outcome, Is.EqualTo("scheduled"));
        Assert.ThrowsAsync<InvalidOperationException>(async () => await workflow.SchedulePurchaseOrderLine(id, order.Id, lineId, warehouse.Id, Date.AddDays(2)));
        var late = await Planner().PreviewShortages(item.Id, warehouse.Id, Date);
        Assert.That(late.Calculation.TotalShortage, Is.EqualTo(8));
        Assert.That(late.Calculation.Demand.Single().Purchasing.Single().ExpediteRequired, Is.True);
        await workflow.SchedulePurchaseOrderLine(Guid.NewGuid(), order.Id, lineId, warehouse.Id, Date.AddDays(1));
        var timely = await Planner().PreviewShortages(item.Id, warehouse.Id, Date);
        Assert.That(timely.Calculation.TotalShortage, Is.Zero);
        Assert.That(timely.Calculation.Demand.Single().Sources.Single().SourceId, Is.EqualTo(lineId));
        Assert.That((await demand.Workflow.CancelOrder(Guid.NewGuid(), demand.OrderId, "Customer withdrew")).Outcome, Is.EqualTo("cancelled"));
        Assert.That((await Planner().PreviewShortages(item.Id, warehouse.Id, Date)).Calculation.Demand, Is.Empty);
    }

    [Test]
    public async Task Overdue_receipts_inactive_suppliers_and_other_warehouses_do_not_supply_false_coverage()
    {
        await Demand(12, 0);
        await workflow.SetSupplierItem(vendor.Id, item.Id, 4, 5m, "SUP-ITEM");
        await workflow.SchedulePurchaseOrderLine(Guid.NewGuid(), order.Id, lineId, warehouse.Id, Date);
        var preview = await Planner().PreviewShortages(item.Id, warehouse.Id, Date.AddDays(1));
        Assert.That(preview.Issues.Any(i => i.Code == "UnavailableIncomingSupply"), Is.True);
        Assert.That(preview.Calculation.TotalShortage, Is.EqualTo(12));
        vendor.Deactivate(); await contexts.OfType<DERP.Vendors.VendorsDbContext>().Single().SaveChangesAsync();
        Assert.That((await Planner().PreviewShortages(item.Id, warehouse.Id, Date)).Suppliers, Is.Empty);
        var other = new WarehouseFacility("Other warehouse");
        var warehouses = contexts.OfType<WarehouseDbContext>().Single(); warehouses.Add(other); await warehouses.SaveChangesAsync();
        await workflow.SchedulePurchaseOrderLine(Guid.NewGuid(), order.Id, lineId, other.Id, Date.AddDays(1));
        var isolated = await Planner().PreviewShortages(item.Id, warehouse.Id, Date);
        Assert.That(isolated.Supply.Any(s => s.Kind == PlanningSupplyKind.PurchaseOrderLine), Is.False);
    }

    [Test]
    public async Task Draft_supply_is_excluded_and_fully_received_PO_is_not_counted_twice()
    {
        await Demand(15, 3);
        await workflow.SetSupplierItem(vendor.Id, item.Id, 1, 5m, "SUP-ITEM");
        await workflow.SchedulePurchaseOrderLine(Guid.NewGuid(), order.Id, lineId, warehouse.Id, Date.AddDays(1));
        var draft = await workflow.CreatePurchaseOrder(Guid.NewGuid(), vendor.Id, Date);
        await workflow.AddPurchaseOrderLine(Guid.NewGuid(), draft.Id, item.Id, 100, 5);
        var draftLine = (await workflow.OrderLineage(draft.Id)).Lines.Single().OrderLineId;
        await workflow.SchedulePurchaseOrderLine(Guid.NewGuid(), draft.Id, draftLine, warehouse.Id, Date.AddDays(1));
        await Receive();
        var preview = await Planner().PreviewShortages(item.Id, warehouse.Id, Date);
        Assert.That(preview.OnHand, Is.EqualTo(10));
        Assert.That(preview.Supply.Count(s => s.Kind == PlanningSupplyKind.PurchaseOrderLine), Is.Zero);
        Assert.That(preview.Calculation.TotalShortage, Is.EqualTo(5));
    }

    [Test]
    public async Task Purchase_scheduling_preview_and_migration_upgrade_preserve_unscheduled_legacy_intent()
    {
        var migrator = Po.GetService<IMigrator>();
        await migrator.MigrateAsync(Po.Database.GetMigrations().Single(m => m.EndsWith("_PurchaseReceiving")));
        await migrator.MigrateAsync();
        Assert.That(await Po.LineSchedules.CountAsync(), Is.Zero);
        Assert.That(await Po.SupplierItems.CountAsync(), Is.Zero);
        var preview = await workflow.ExplainPurchaseOrderLineSchedule(order.Id, lineId, warehouse.Id, Date.AddDays(2));
        Assert.That(preview.DefinitionVersion, Is.EqualTo(1));
        Assert.That(preview.Evaluation.Outcome, Is.EqualTo("scheduled"));
        Assert.That(await Po.LineSchedules.CountAsync(), Is.Zero);
        var actual = await workflow.SchedulePurchaseOrderLine(Guid.NewGuid(), order.Id, lineId, warehouse.Id, Date.AddDays(2));
        Assert.That(actual.Evaluation().Steps, Is.EqualTo(preview.Evaluation.Steps));
    }

    [Test]
    public async Task Planning_fails_closed_if_related_documents_are_not_authorized()
    {
        await Demand(8);
        Assert.ThrowsAsync<UnauthorizedAccessException>(async () => await Planner(new Deny("ReadOrder")).PreviewShortages(item.Id, warehouse.Id, Date));
        Assert.ThrowsAsync<UnauthorizedAccessException>(async () => await Planner(new Deny("ReadPurchaseOrder")).PreviewShortages(item.Id, warehouse.Id, Date));
        Assert.ThrowsAsync<UnauthorizedAccessException>(async () => await Planner(new Deny("ReadStock")).PreviewShortages(item.Id, warehouse.Id, Date));
        Assert.ThrowsAsync<UnauthorizedAccessException>(async () => await Make(new Deny("SchedulePurchaseOrderLine")).SchedulePurchaseOrderLine(Guid.NewGuid(), order.Id, lineId, warehouse.Id, Date));
    }
}
