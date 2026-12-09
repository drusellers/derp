using DERP.Abstractions;
using DERP.OrderToCash;
using DERP.Warehouse;
using DERP.WarehouseManagement;
using Microsoft.EntityFrameworkCore;

namespace DERP.FunctionalDesign.Tests;

public sealed partial class FunctionalDesignOperationsTests
{
    [Test]
    public async Task Warehouse_execution_review_checks_independent_existing_policy_and_stales_after_policy_changes()
    {
        var db = contexts.OfType<WarehouseDbContext>().Single();
        var warehouse = new WarehouseFacility("MAIN", "Main warehouse");
        warehouse.AddBin("STAGE", "Outbound staging");
        db.Add(warehouse); await db.SaveChangesAsync();
        var created = await Service().Create(new(Guid.NewGuid(), Guid.NewGuid(), "Warehouse execution", "warehouse-execution", 1, ""));
        await Service().SaveAnswers(created.SessionId, new(Guid.NewGuid(), created.Version,
            [DesignDocumentTests.Answer("facility", "MAIN"), DesignDocumentTests.Answer("picking", "optional"), DesignDocumentTests.Answer("packing", "required")]));
        var mismatch = await Service().Preview(created.SessionId);
        Assert.That(mismatch.CanApply, Is.False);
        Assert.That(mismatch.Changes, Is.Empty, "The interview checks policies; it does not write domain setup.");
        var sales = new SalesAccounting(source, new AccountingAccounts(Guid.Empty, Guid.Empty, Guid.Empty), TimeProvider.System, new Actor(), new Access(), eventPublishers: DERP.ApplicationComposition.EventPublisherComposition.Create(new Actor()));
        var work = new WarehouseExecutionOperations(source, new Actor(), TimeProvider.System, new Access(), sales);
        warehouse = await work.SetPolicy(Guid.NewGuid(), warehouse.Id, warehouse.Version, false, true);
        var ready = await Service().Preview(created.SessionId);
        Assert.That(ready.CanApply, Is.True);
        Assert.That(ready.Changes, Is.Empty);
        Assert.That(ready.References.Single(r => r.Kind == "warehouse").RequirePacking, Is.True);
        warehouse = await work.SetPolicy(Guid.NewGuid(), warehouse.Id, warehouse.Version, true, true);
        Assert.ThrowsAsync<OperationBlockedException>(() => Service().Apply(created.SessionId, ApplyRequest(ready)));
        var current = await Service().Detail(created.SessionId);
        await Service().SaveAnswers(created.SessionId, new(Guid.NewGuid(), current.Session.Version,
            [DesignDocumentTests.Answer("picking", "required"), DesignDocumentTests.Answer("staging", "MAIN/STAGE")]));
        var fresh = await Service().Preview(created.SessionId);
        Assert.That(fresh.CanApply, Is.True);
        await Service().Apply(created.SessionId, ApplyRequest(fresh));
        Assert.That(await contexts.OfType<WarehouseManagementDbContext>().Single().Shipments.CountAsync(), Is.Zero);
        Assert.That(await Config.ConfigurationEntries.CountAsync(), Is.Zero);
        Assert.ThrowsAsync<UnauthorizedAccessException>(() => Service("ReadWarehouse").Preview(created.SessionId));
    }
}
