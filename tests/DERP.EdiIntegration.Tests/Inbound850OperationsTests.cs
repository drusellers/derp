using DERP.Customers;
using DERP.EDI;
using DERP.Inventory;
using DERP.Migrations;
using DERP.OrderToCash;
using DERP.Sales;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace DERP.EdiIntegration.Tests;

public sealed partial class PartnerOperationsTests
{
    private async Task<(TradingPartner Profile, Guid Version, Guid CustomerId, string Text)> InboundSetup()
    {
        await using var scope = provider.CreateAsyncScope();
        var customers = scope.ServiceProvider.GetRequiredService<CustomersDbContext>();
        var customer = new Customer("EDI-C-" + Guid.NewGuid().ToString("N")[..8], "EDI customer");
        customers.Add(customer); await customers.SaveChangesAsync();
        var inventory = scope.ServiceProvider.GetRequiredService<InventoryDbContext>();
        var item = new Item("EDI-I-" + Guid.NewGuid().ToString("N")[..8], "EDI item", 99);
        inventory.Add(item); await inventory.SaveChangesAsync();
        var profile = Demo850Tests.Profile() with { Code = "INBOUND-" + Guid.NewGuid().ToString("N")[..8] };
        var row = await scope.ServiceProvider.GetRequiredService<PartnerOperations>().SaveCustomer(profile, Guid.Empty, customer.Id, true, customers);
        return (profile, row.Version, customer.Id, Inbound850Tests.Example(item.Number));
    }

    [Test]
    public async Task Customer_enrollment_preview_and_atomic_draft_creation_are_replayable()
    {
        var setup = await InboundSetup();
        await using var scope = provider.CreateAsyncScope();
        var imports = scope.ServiceProvider.GetRequiredService<Inbound850Operations>();
        var preview = await imports.Preview(setup.Profile.Id, setup.Text);
        Assert.That(preview.Lines.Single().UnitPrice, Is.EqualTo(10.1234m));
        await using var source = NpgsqlDataSource.Create(connection);
        var sales = new SalesAccounting(source, new(Guid.Empty, Guid.Empty, Guid.Empty), TimeProvider.System, new Actor(), authorizer, eventPublishers: DERP.ApplicationComposition.EventPublisherComposition.Create(new Actor()));
        var concurrent = await Task.WhenAll(Enumerable.Range(0, 2).Select(async _ =>
        {
            await using var child = provider.CreateAsyncScope();
            return await child.ServiceProvider.GetRequiredService<Inbound850Operations>().Create(sales, setup.Profile.Id, setup.Text, preview.ReviewFingerprint);
        }));
        var id = concurrent[0];
        Assert.That(concurrent, Is.All.EqualTo(id));
        Assert.That(await imports.Create(sales, setup.Profile.Id, setup.Text, preview.ReviewFingerprint), Is.EqualTo(id));
        await using var db = new SalesDbContext(ModuleContexts.Options<SalesDbContext>("sales", connection));
        var order = await db.SalesOrders.Include(o => o.Lines).SingleAsync(o => o.Id == id);
        Assert.Multiple(() =>
        {
            Assert.That(order.Status, Is.EqualTo(OrderStatus.Draft));
            Assert.That(order.CustomerId, Is.EqualTo(setup.CustomerId));
            Assert.That(order.CustomerPurchaseOrderNumber, Is.EqualTo("CUSTOMER-PO-1"));
            Assert.That(order.ShipToId, Is.Null);
            Assert.That(order.BillToId, Is.Null);
            Assert.That(order.Lines.Single().Quantity, Is.EqualTo(2.3456m));
            Assert.That(order.Lines.Single().UnitPrice, Is.EqualTo(10.1234m));
            Assert.That(order.CreatedBy, Is.EqualTo("edi-test"));
        });
        Assert.That(await db.Operations.CountAsync(o => o.SalesOrderId == id), Is.EqualTo(1));
        var changed = setup.Text.Replace("10.1234", "11.1234");
        var changedPreview = await imports.Preview(setup.Profile.Id, changed);
        Assert.ThrowsAsync<InvalidOperationException>(() => imports.Create(sales, setup.Profile.Id, changed, changedPreview.ReviewFingerprint));
        Assert.That(await db.SalesOrders.CountAsync(o => o.CustomerId == setup.CustomerId), Is.EqualTo(1));
    }

    [Test]
    public async Task Stale_review_unknown_item_unit_and_envelope_mismatch_create_nothing()
    {
        var setup = await InboundSetup();
        await using var scope = provider.CreateAsyncScope();
        var imports = scope.ServiceProvider.GetRequiredService<Inbound850Operations>();
        var preview = await imports.Preview(setup.Profile.Id, setup.Text);
        Assert.ThrowsAsync<ArgumentException>(() => imports.Preview(setup.Profile.Id, setup.Text.Replace("*EA*", "*KG*")));
        Assert.ThrowsAsync<ArgumentException>(() => imports.Preview(setup.Profile.Id, Inbound850Tests.Example("MISSING")));
        Assert.ThrowsAsync<X12Exception>(() => imports.Preview(setup.Profile.Id, setup.Text.Replace("ACME", "OTHER")));
        await using var source = NpgsqlDataSource.Create(connection);
        var sales = new SalesAccounting(source, new(Guid.Empty, Guid.Empty, Guid.Empty), TimeProvider.System, new Actor(), authorizer, eventPublishers: DERP.ApplicationComposition.EventPublisherComposition.Create(new Actor()));
        Assert.ThrowsAsync<ArgumentException>(() => imports.Create(sales, setup.Profile.Id, setup.Text, "stale"));
        var operations = scope.ServiceProvider.GetRequiredService<PartnerOperations>();
        var customers = scope.ServiceProvider.GetRequiredService<CustomersDbContext>();
        await operations.SaveCustomer(setup.Profile, setup.Version, setup.CustomerId, false, customers);
        Assert.ThrowsAsync<ArgumentException>(() => imports.Create(sales, setup.Profile.Id, setup.Text, preview.ReviewFingerprint));
        await using var db = new SalesDbContext(ModuleContexts.Options<SalesDbContext>("sales", connection));
        Assert.That(await db.SalesOrders.AnyAsync(o => o.CustomerId == setup.CustomerId), Is.False);
        authorizer.Allowed = false;
        try { Assert.ThrowsAsync<UnauthorizedAccessException>(() => imports.Preview(setup.Profile.Id, setup.Text)); }
        finally { authorizer.Allowed = true; }
    }

    [Test]
    public async Task Customer_links_are_unique_versioned_and_cannot_be_reassigned()
    {
        var setup = await InboundSetup();
        await using var scope = provider.CreateAsyncScope();
        var ops = scope.ServiceProvider.GetRequiredService<PartnerOperations>();
        var customers = scope.ServiceProvider.GetRequiredService<CustomersDbContext>();
        Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => ops.SaveCustomer(setup.Profile, Guid.NewGuid(), setup.CustomerId, true, customers));
        Assert.ThrowsAsync<ArgumentException>(() => ops.SaveCustomer(setup.Profile with { Id = Guid.NewGuid(), Code = "DUP-" + Guid.NewGuid().ToString("N")[..8] },
            Guid.Empty, setup.CustomerId, true, customers));
        var other = new Customer("OTHER-" + Guid.NewGuid().ToString("N")[..8], "Other customer");
        customers.Add(other); await customers.SaveChangesAsync();
        Assert.ThrowsAsync<ArgumentException>(() => ops.SaveCustomer(setup.Profile, setup.Version, other.Id, true, customers));
        Assert.That((await ops.Get(setup.Profile.Id))!.CustomerId, Is.EqualTo(setup.CustomerId));
    }

    [Test]
    public async Task Batch_validation_failure_rolls_back_the_entire_order()
    {
        var setup = await InboundSetup();
        await using var scope = provider.CreateAsyncScope();
        var imports = scope.ServiceProvider.GetRequiredService<Inbound850Operations>();
        var preview = await imports.Preview(setup.Profile.Id, setup.Text);
        await using var source = NpgsqlDataSource.Create(connection);
        var sales = new SalesAccounting(source, new(Guid.Empty, Guid.Empty, Guid.Empty), TimeProvider.System, new Actor(), authorizer, eventPublishers: DERP.ApplicationComposition.EventPublisherComposition.Create(new Actor()));
        var id = Guid.NewGuid();
        Assert.ThrowsAsync<ArgumentException>(() => sales.CreateImportedDraft(id, setup.CustomerId, preview.Order.Date,
            preview.Order.PurchaseOrderNumber, preview.SourceFingerprint,
            [preview.Lines[0], preview.Lines[0] with { ItemId = Guid.NewGuid() }], (_, _) => Task.CompletedTask));
        await using var db = new SalesDbContext(ModuleContexts.Options<SalesDbContext>("sales", connection));
        Assert.That(await db.SalesOrders.AnyAsync(o => o.Id == id), Is.False);
        Assert.That(await db.Operations.AnyAsync(o => o.Id == id), Is.False);
    }
}
