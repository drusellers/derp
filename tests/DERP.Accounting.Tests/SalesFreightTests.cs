using DERP.Abstractions;
using DERP.Locations;
using DERP.OrderToCash;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DERP.Accounting.Tests;

public sealed partial class SalesAccountingTests
{
    private async Task<Location> FreightOrigin()
    {
        var origin = new Location("MAIN", "Fictional shipping origin");
        origin.SetAddress(new("Warehouse", "100 Example Lane", null, "Austin", "TX", "78701", "US"));
        var db = contexts.OfType<LocationsDbContext>().Single();
        db.Add(origin); await db.SaveChangesAsync();
        return origin;
    }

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
        var locationDb = contexts.OfType<LocationsDbContext>().Single();
        origin.SetAddress(new("Changed origin", "99 Changed St", null, "Dallas", "TX", "75001", "US"));
        await locationDb.SaveChangesAsync();
        Assert.That((await setup.Workflow.QuoteOrderFreight(command, setup.OrderId, origin.Id, setup.ShipToId, null, service, Date)).Id, Is.EqualTo(result.Id));
        var receipt = (await setup.Workflow.FreightHistory(setup.OrderId)).Calculations.Single();
        Assert.That(receipt.OriginAddressJson, Does.Contain("100 Example Lane"));
        Assert.That(receipt.Amount, Is.EqualTo(amount));
        Assert.That(await Gl.JournalEntries.CountAsync(), Is.Zero);
        Assert.ThrowsAsync<InvalidOperationException>(() => setup.Workflow.QuoteOrderFreight(command, setup.OrderId, origin.Id, setup.ShipToId, null, "two-day", Date.AddDays(1)));
        await setup.Workflow.CalculateOrderTax(Guid.NewGuid(), setup.OrderId);
        await setup.Workflow.SubmitOrder(Guid.NewGuid(), setup.OrderId);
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
        origin.SetAddress(null); await contexts.OfType<LocationsDbContext>().Single().SaveChangesAsync();
        Assert.ThrowsAsync<OperationBlockedException>(() => setup.Workflow.QuoteOrderFreight(Guid.NewGuid(), setup.OrderId, origin.Id, setup.ShipToId, null, "three-day", Date));
        Assert.That((await setup.Workflow.FreightHistory(setup.OrderId)).Calculations, Has.Count.EqualTo(2));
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
            freightProvider: new CallbackFreight(_ => throw new InvalidOperationException("Test provider failure")));
        Assert.ThrowsAsync<InvalidOperationException>(() => failing.QuoteOrderFreight(Guid.NewGuid(), setup.OrderId,
            origin.Id, setup.ShipToId, null, "three-day", Date));
        foreach (var permission in new[] { "QuoteOrderFreight", "ReadLocation", "ReadCustomerAddress" })
        {
            var denied = new SalesAccounting(source, setup.Accounts, new FixedTime(), new Actor(), new DenyFreight(permission));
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
            origin.Deactivate(); await contexts.OfType<LocationsDbContext>().Single().SaveChangesAsync();
            return await new SimulatedFreightProvider().Quote(request);
        });
        var wf = new SalesAccounting(source, setup.Accounts, new FixedTime(), new Actor(), new AllowOperations(), freightProvider: provider);
        Assert.ThrowsAsync<OperationBlockedException>(() => wf.QuoteOrderFreight(Guid.NewGuid(), setup.OrderId, origin.Id, setup.ShipToId, null, "three-day", Date));
        Assert.That((await wf.FreightHistory(setup.OrderId)).Calculations, Is.Empty);
        Assert.That((await wf.TaxHistory(setup.OrderId)).Order.ShippingAmount, Is.EqualTo(10.01m));
    }
}
