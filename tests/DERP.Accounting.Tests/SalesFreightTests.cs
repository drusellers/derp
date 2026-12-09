using DERP.Abstractions;
using DERP.Warehouse;
using DERP.OrderToCash;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DERP.Accounting.Tests;

public sealed partial class SalesAccountingTests
{
    private async Task<WarehouseFacility> FreightOrigin()
    {
        var origin = new WarehouseFacility("MAIN", "Fictional shipping origin");
        origin.SetAddress(new("Warehouse", "100 Example Lane", null, "Austin", "TX", "78701", "US"));
        var db = contexts.OfType<WarehouseDbContext>().Single();
        db.Add(origin); await db.SaveChangesAsync();
        return origin;
    }

    [TestCase("first-class", 5)]
    [TestCase("one-day", 30)]
    [TestCase("two-day", 20)]
    [TestCase("three-day", 10)]
    public async Task Freight_quotes_snapshot_addresses_replay_and_flow_once_into_split_invoices(string service, decimal amount)
    {
        var setup = await TaxDraft();
        var origin = await FreightOrigin();
        var command = Guid.NewGuid();
        await setup.Workflow.CalculateOrderTax(Guid.NewGuid(), setup.OrderId);
        var result = await setup.Workflow.QuoteOrderFreight(command, setup.OrderId, origin.Id, setup.ShipToId, null, service, Date);
        Assert.That((await setup.Workflow.TaxHistory(setup.OrderId)).Order.CurrentTaxCalculationId, Is.Null);
        var locationDb = contexts.OfType<WarehouseDbContext>().Single();
        origin.SetAddress(new("Changed origin", "99 Changed St", null, "Dallas", "TX", "75001", "US"));
        await locationDb.SaveChangesAsync();
        Assert.That((await setup.Workflow.QuoteOrderFreight(command, setup.OrderId, origin.Id, setup.ShipToId, null, service, Date)).Id, Is.EqualTo(result.Id));
        var receipt = (await setup.Workflow.FreightHistory(setup.OrderId)).Calculations.Single();
        Assert.That(receipt.OriginAddressJson, Does.Contain("100 Example Lane"));
        Assert.That(receipt.Amount, Is.EqualTo(amount));
        Assert.That(await Gl.JournalEntries.CountAsync(), Is.Zero);
        Assert.ThrowsAsync<InvalidOperationException>(() => setup.Workflow.QuoteOrderFreight(command, setup.OrderId, origin.Id, setup.ShipToId, null, "two-day", Date.AddDays(1)));
        await setup.Workflow.CalculateOrderTax(Guid.NewGuid(), setup.OrderId);
        await setup.Workflow.SubmitAndApproveOrder(Guid.NewGuid(), setup.OrderId);
        var first = await setup.Workflow.PrepareInvoice(Guid.NewGuid(), setup.OrderId, Date, Date.AddDays(30),
            new Dictionary<Guid, decimal> { [setup.LineId] = 1 });
        var last = await setup.Workflow.PrepareInvoice(Guid.NewGuid(), setup.OrderId, Date, Date.AddDays(30));
        Assert.That(first.ShippingAmount + last.ShippingAmount, Is.EqualTo(amount));
        await setup.Workflow.PostInvoice(first.Id, Date); await setup.Workflow.PostInvoice(last.Id, Date);
        Assert.That(await Gl.Postings.Where(p => p.AccountId == setup.Accounts.ShippingRevenue).SumAsync(p => p.Credit), Is.EqualTo(amount));
        Assert.That((await setup.Workflow.Reconcile(Date)).Difference, Is.Zero);
        Assert.ThrowsAsync<OperationBlockedException>(() => setup.Workflow.QuoteOrderFreight(Guid.NewGuid(), setup.OrderId, origin.Id, setup.ShipToId, null, service, Date));
        await using var connection = await source.OpenConnectionAsync();
        foreach (var sql in new[] { "UPDATE sales.sales_order_freight_calculations SET amount = 0",
            "DELETE FROM sales.sales_order_freight_calculations", "TRUNCATE sales.sales_order_freight_calculations" })
        {
            await using var cmd = new NpgsqlCommand(sql, connection);
            Assert.ThrowsAsync<PostgresException>(async () => await cmd.ExecuteNonQueryAsync());
        }
    }

    [Test]
    public async Task Freight_requotes_append_and_manual_delivery_clears_current_receipt_not_history()
    {
        var setup = await TaxDraft();
        var origin = await FreightOrigin();
        await setup.Workflow.QuoteOrderFreight(Guid.NewGuid(), setup.OrderId, origin.Id, setup.ShipToId, null, "three-day", Date);
        await setup.Workflow.QuoteOrderFreight(Guid.NewGuid(), setup.OrderId, origin.Id, setup.ShipToId, null, "one-day", Date);
        Assert.That((await setup.Workflow.FreightHistory(setup.OrderId)).Calculations, Has.Count.EqualTo(2));
        await setup.Workflow.SetOrderDelivery(Guid.NewGuid(), setup.OrderId, setup.ShipToId, null, 0);
        var history = await setup.Workflow.FreightHistory(setup.OrderId);
        Assert.That(history.CurrentId, Is.Null);
        Assert.That(history.Calculations, Has.Count.EqualTo(2));
        Assert.That((await setup.Workflow.TaxHistory(setup.OrderId)).Order.ShippingAmount, Is.Zero);
        origin.SetAddress(null); await contexts.OfType<WarehouseDbContext>().Single().SaveChangesAsync();
        Assert.ThrowsAsync<OperationBlockedException>(() => setup.Workflow.QuoteOrderFreight(Guid.NewGuid(), setup.OrderId, origin.Id, setup.ShipToId, null, "three-day", Date));
        Assert.That((await setup.Workflow.FreightHistory(setup.OrderId)).Calculations, Has.Count.EqualTo(2));
    }

    [Test]
    public async Task Configured_charges_and_carrier_names_are_snapshotted_and_replay_ignores_later_changes()
    {
        var setup = await TaxDraft(); var origin = await FreightOrigin();
        IReadOnlyList<FreightCarrier> catalog = [new("demo-postal", "Teaching Mail", [new("first-class", "Economy", null, 7.25m)])];
        var wf = new SalesAccounting(source, setup.Accounts, new FixedTime(), new Actor(), new AllowOperations(), freightCatalog: () => catalog, eventPublishers: DERP.ApplicationComposition.EventPublisherComposition.Create(new Actor()));
        var command = Guid.NewGuid();
        await wf.QuoteOrderFreight(command, setup.OrderId, origin.Id, setup.ShipToId, null, "first-class", Date, carrierId: "demo-postal");
        var receipt = (await wf.FreightHistory(setup.OrderId)).Calculations.Single();
        Assert.That(receipt.CarrierName, Is.EqualTo("Teaching Mail"));
        Assert.That(receipt.ServiceName, Is.EqualTo("Economy"));
        Assert.That(receipt.Amount, Is.EqualTo(7.25m));
        Assert.That(receipt.CalendarDays, Is.Null);
        Assert.That(receipt.EstimatedDeliveryDate, Is.Null);
        catalog = [new("demo-postal", "Renamed", [new("first-class", "Economy", null, 99m)])];
        await wf.QuoteOrderFreight(command, setup.OrderId, origin.Id, setup.ShipToId, null, "first-class", Date, carrierId: "demo-postal");
        Assert.That((await wf.FreightHistory(setup.OrderId)).Calculations.Single().Amount, Is.EqualTo(7.25m));
        Assert.ThrowsAsync<ArgumentException>(() => wf.QuoteOrderFreight(Guid.NewGuid(), setup.OrderId, origin.Id,
            setup.ShipToId, null, "first-class", Date, carrierId: "demo-express"));
        var late = new SalesAccounting(source, setup.Accounts, new FixedTime(), new Actor(), new AllowOperations(),
            freightProvider: new CallbackFreight(async request =>
            {
                catalog = [new("demo-postal", "Renamed", [new("first-class", "Economy", null, 88m)])];
                return await new SimulatedFreightProvider().Quote(request);
            }), freightCatalog: () => catalog, eventPublishers: DERP.ApplicationComposition.EventPublisherComposition.Create(new Actor()));
        Assert.ThrowsAsync<OperationBlockedException>(() => late.QuoteOrderFreight(Guid.NewGuid(), setup.OrderId,
            origin.Id, setup.ShipToId, null, "first-class", Date));
        Assert.That((await wf.FreightHistory(setup.OrderId)).Calculations.Count, Is.EqualTo(1));
    }

    [Test]
    public async Task Ship_via_snapshots_routing_replays_after_configuration_changes_and_rejects_late_policy_changes()
    {
        var setup = await TaxDraft(); var origin = await FreightOrigin();
        IReadOnlyList<ShipViaPolicy> policies = ShipViaCatalog.Defaults;
        var wf = new SalesAccounting(source, setup.Accounts, new FixedTime(), new Actor(), new AllowOperations(),
            shipViaCatalog: () => policies, eventPublishers: DERP.ApplicationComposition.EventPublisherComposition.Create(new Actor()));
        var command = Guid.NewGuid();
        await wf.QuoteOrderFreight(command, setup.OrderId, origin.Id, setup.ShipToId, null, "", Date, shipViaId: "standard");
        var receipt = (await wf.FreightHistory(setup.OrderId)).Calculations.Single();
        Assert.That(receipt.ServiceId, Is.EqualTo("three-day"));
        Assert.That(receipt.Amount, Is.EqualTo(10));
        Assert.That(ShipViaCatalog.FromReceipt(receipt.RequestJson)!.Name, Is.EqualTo("Standard"));
        Assert.That(receipt.RequestJson, Does.Contain("Candidates"));
        policies = [new("standard", "Renamed", 1, ["one-day"])];
        await wf.QuoteOrderFreight(command, setup.OrderId, origin.Id, setup.ShipToId, null, "", Date, shipViaId: "standard");
        Assert.That((await wf.FreightHistory(setup.OrderId)).Calculations.Single().Amount, Is.EqualTo(10));
        var late = new SalesAccounting(source, setup.Accounts, new FixedTime(), new Actor(), new AllowOperations(),
            freightProvider: new CallbackFreight(async request =>
            {
                policies = [new("standard", "Changed while quoting", 1, ["one-day"])];
                return await new SimulatedFreightProvider().Quote(request);
            }), shipViaCatalog: () => policies, eventPublishers: DERP.ApplicationComposition.EventPublisherComposition.Create(new Actor()));
        Assert.ThrowsAsync<OperationBlockedException>(() => late.QuoteOrderFreight(Guid.NewGuid(), setup.OrderId,
            origin.Id, setup.ShipToId, null, "", Date, shipViaId: "standard"));
        Assert.That((await wf.FreightHistory(setup.OrderId)).Calculations.Count, Is.EqualTo(1));
        Assert.ThrowsAsync<ArgumentException>(() => wf.QuoteOrderFreight(Guid.NewGuid(), setup.OrderId,
            origin.Id, setup.ShipToId, null, "one-day", Date, shipViaId: "standard"));
    }

    private sealed class DenyFreight(string denied) : IOperationAuthorizer
    {
        public Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken cancellationToken = default) =>
            Task.FromResult(operation != denied);
    }

    [Test]
    public async Task Freight_failure_and_denied_resource_access_leave_delivery_unchanged()
    {
        var setup = await TaxDraft(); var origin = await FreightOrigin();
        var failing = new SalesAccounting(source, setup.Accounts, new FixedTime(), new Actor(), new AllowOperations(),
            freightProvider: new CallbackFreight(_ => throw new InvalidOperationException("Test provider failure")), eventPublishers: DERP.ApplicationComposition.EventPublisherComposition.Create(new Actor()));
        Assert.ThrowsAsync<InvalidOperationException>(() => failing.QuoteOrderFreight(Guid.NewGuid(), setup.OrderId,
            origin.Id, setup.ShipToId, null, "three-day", Date));
        foreach (var permission in new[] { "QuoteOrderFreight", "ReadWarehouse", "ReadCustomerAddress" })
        {
            var denied = new SalesAccounting(source, setup.Accounts, new FixedTime(), new Actor(), new DenyFreight(permission), eventPublishers: DERP.ApplicationComposition.EventPublisherComposition.Create(new Actor()));
            Assert.ThrowsAsync<UnauthorizedAccessException>(() => denied.QuoteOrderFreight(Guid.NewGuid(), setup.OrderId,
                origin.Id, setup.ShipToId, null, "three-day", Date));
        }
        Assert.That((await setup.Workflow.FreightHistory(setup.OrderId)).Calculations, Is.Empty);
        Assert.That((await setup.Workflow.TaxHistory(setup.OrderId)).Order.ShippingAmount, Is.EqualTo(10.01m));
        Assert.That(await Gl.JournalEntries.CountAsync(), Is.Zero);
    }

    private sealed class CallbackFreight(Func<FreightRequest, Task<FreightResult>> callback) : IFreightProvider
    { public Task<FreightResult> Quote(FreightRequest request, CancellationToken ct = default) => callback(request); }

    [Test]
    public async Task Late_freight_result_cannot_overwrite_changed_master_data()
    {
        var setup = await TaxDraft(); var origin = await FreightOrigin();
        var provider = new CallbackFreight(async request =>
        {
            origin.Deactivate(); await contexts.OfType<WarehouseDbContext>().Single().SaveChangesAsync();
            return await new SimulatedFreightProvider().Quote(request);
        });
        var wf = new SalesAccounting(source, setup.Accounts, new FixedTime(), new Actor(), new AllowOperations(), freightProvider: provider, eventPublishers: DERP.ApplicationComposition.EventPublisherComposition.Create(new Actor()));
        Assert.ThrowsAsync<OperationBlockedException>(() => wf.QuoteOrderFreight(Guid.NewGuid(), setup.OrderId, origin.Id, setup.ShipToId, null, "three-day", Date));
        Assert.That((await wf.FreightHistory(setup.OrderId)).Calculations, Is.Empty);
        Assert.That((await wf.TaxHistory(setup.OrderId)).Order.ShippingAmount, Is.EqualTo(10.01m));
    }
}
