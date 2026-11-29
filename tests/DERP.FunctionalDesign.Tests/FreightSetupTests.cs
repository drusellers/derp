using DERP.Abstractions;
using DERP.Customers;
using DERP.Warehouse;
using DERP.OrderToCash;
using Microsoft.EntityFrameworkCore;

namespace DERP.FunctionalDesign.Tests;

public sealed partial class FunctionalDesignOperationsTests
{
    private async Task<(DesignCommandResult Interview, WarehouseFacility Origin)> FreightInterview()
    {
        var warehouses = contexts.OfType<WarehouseDbContext>().Single();
        var origin = new WarehouseFacility("MAIN", "Origin");
        origin.SetAddress(new("Warehouse", "100 Example Lane", null, "Austin", "TX", "78701", "US"));
        warehouses.Add(origin); await warehouses.SaveChangesAsync();
        var customers = contexts.OfType<CustomersDbContext>().Single();
        var customer = new Customer("C1", "Receiver");
        customers.Add(customer); await customers.SaveChangesAsync();
        customers.Add(new CustomerShipTo(Guid.NewGuid(), customer.Id, "MAIN", new("Receiver", "1 Destination St", null, "Austin", "TX", "78701", "US")));
        await customers.SaveChangesAsync();
        var created = await Service().Create(new(Guid.NewGuid(), Guid.NewGuid(), "Freight", "simulated-freight", 1, "Development"));
        var answered = await Service().SaveAnswers(created.SessionId, new(Guid.NewGuid(), created.Version, [
            DesignDocumentTests.Answer("freight-provider", "simulated"),
            DesignDocumentTests.Answer("freight-origin", "MAIN"),
            DesignDocumentTests.Answer("freight-service", "three-day"),
            DesignDocumentTests.Answer("ship-to-customer", "C1"),
            DesignDocumentTests.Answer("shipping-revenue-account", "4100")
        ]));
        return (answered, origin);
    }
    private FreightSettingsOperations FreightSettings(string? deny = null) => new(source, TimeProvider.System, new Actor(), new Access(deny));

    [Test]
    public async Task Freight_FDD_and_direct_settings_fence_each_other_and_warehouse_edits()
    {
        var (interview, origin) = await FreightInterview();
        var before = await FreightSettings().Read("Development");
        var plan = await Service().Preview(interview.SessionId);
        Assert.That(plan.CanApply, Is.True);
        await FreightSettings().Save("Development", new(before.Version, origin.Id, "two-day"));
        Assert.ThrowsAsync<OperationBlockedException>(() => Service().Apply(interview.SessionId, ApplyRequest(plan)));
        var fresh = await Service().Preview(interview.SessionId);
        var settingsBeforeApply = await FreightSettings().Read("Development");
        await Service().Apply(interview.SessionId, ApplyRequest(fresh));
        Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => FreightSettings().Save("Development", new(settingsBeforeApply.Version, origin.Id, "one-day")));
        var configured = await FreightSettings().Read("Development");
        Assert.That(configured.Origin.Value, Is.EqualTo(origin.Id.ToString()));
        Assert.That(configured.Service.Value, Is.EqualTo("three-day"));
        var again = await Service().Preview(interview.SessionId);
        origin.SetAddress(new("Warehouse", "200 Changed Lane", null, "Austin", "TX", "78701", "US"));
        await contexts.OfType<WarehouseDbContext>().Single().SaveChangesAsync();
        Assert.ThrowsAsync<OperationBlockedException>(() => Service().Apply(interview.SessionId, ApplyRequest(again)));
        Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => FreightSettings().Save("Development", new(configured.Version, origin.Id, "one-day")));
        Assert.ThrowsAsync<UnauthorizedAccessException>(() => FreightSettings("ReadWarehouse").Read("Development"));
        Assert.ThrowsAsync<UnauthorizedAccessException>(() => Service("ReadWarehouse").Preview(interview.SessionId));
    }

    [Test]
    public async Task Freight_settings_preserve_other_scopes_and_reject_incomplete_origins()
    {
        var (_, origin) = await FreightInterview();
        await Set("Unrelated:Value", "retained", "Development");
        await Set(FreightOptions.ServiceKey, "one-day");
        var settings = FreightSettings();
        var inherited = await settings.Read("Development");
        Assert.That(inherited.Service.SourceEnvironment, Is.EqualTo(""));
        await settings.Save("Development", new(inherited.Version, origin.Id, "two-day"));
        Assert.That((await settings.Read("")).Service.Value, Is.EqualTo("one-day"));
        Assert.That(await Config.ConfigurationEntries.AsNoTracking().Where(c => c.Key == "Unrelated:Value").Select(c => c.Value).SingleAsync(), Is.EqualTo("retained"));
        var snapshot = await settings.Read("Development");
        Assert.ThrowsAsync<ArgumentException>(() => settings.Save("Development", new(snapshot.Version, origin.Id, "ups")));
        Assert.ThrowsAsync<UnauthorizedAccessException>(() => FreightSettings("WriteConfiguration").Save("Development", new(snapshot.Version, origin.Id, "one-day")));
        origin.SetAddress(null); await contexts.OfType<WarehouseDbContext>().Single().SaveChangesAsync();
        var missing = await settings.Read("Development");
        Assert.ThrowsAsync<ArgumentException>(() => settings.Save("Development", new(missing.Version, origin.Id, "three-day")));
    }
}
