using DERP.Abstractions;
using DERP.Warehouse;
using Microsoft.EntityFrameworkCore;

namespace DERP.FunctionalDesign.Tests;

public sealed partial class FunctionalDesignOperationsTests
{
    private async Task<DesignCommandResult> WarehouseInterview(string allocation = "manual", string receiving = "direct-bins", string bin = "MAIN/DEFAULT")
    {
        var created = await Service().Create(new(Guid.NewGuid(), Guid.NewGuid(), "Warehouse setup", "warehouse-setup", 1, ""));
        return await Service().SaveAnswers(created.SessionId, new(Guid.NewGuid(), created.Version,
            [DesignDocumentTests.Answer("facility", " main "), DesignDocumentTests.Answer("default-bin", bin),
             DesignDocumentTests.Answer("allocation", allocation), DesignDocumentTests.Answer("receiving", receiving)]));
    }

    [Test]
    public async Task Warehouse_setup_checks_owned_default_and_stale_review_without_changing_masters()
    {
        var interview = await WarehouseInterview();
        var missing = await Service().Preview(interview.SessionId);
        Assert.That(missing.CanApply, Is.False);
        Assert.That(missing.Changes, Is.Empty);
        var db = contexts.OfType<WarehouseDbContext>().Single();
        var warehouse = new WarehouseFacility("MAIN", "Main");
        db.Add(warehouse); await db.SaveChangesAsync();
        var ready = await Service().Preview(interview.SessionId);
        Assert.That(ready.CanApply, Is.True);
        Assert.That(ready.References.Count(r => r.Kind == "warehouse-bin"), Is.EqualTo(1));
        Assert.That(ready.Changes, Is.Empty);
        var second = warehouse.AddBin("SECOND", "Second bin");
        warehouse.ChangeDefaultBin(second); await db.SaveChangesAsync();
        Assert.ThrowsAsync<OperationBlockedException>(() => Service().Apply(interview.SessionId, ApplyRequest(ready)));
        var current = await Service().Detail(interview.SessionId);
        await Service().SaveAnswers(interview.SessionId, new(Guid.NewGuid(), current.Session.Version,
            [DesignDocumentTests.Answer("default-bin", " main / second ")]));
        var fresh = await Service().Preview(interview.SessionId);
        Assert.That(fresh.CanApply, Is.True);
        await Service().Apply(interview.SessionId, ApplyRequest(fresh));
        Assert.That(await db.Bins.CountAsync(), Is.EqualTo(2));
        Assert.That(await db.AllocationGrants.CountAsync(), Is.Zero);
        Assert.That(await Config.ConfigurationEntries.CountAsync(), Is.Zero);
        Assert.ThrowsAsync<UnauthorizedAccessException>(() => Service("ReadWarehouse").Preview(interview.SessionId));
        var exported = DesignDocuments.ReadAnswers(await Service().Export(interview.SessionId));
        Assert.That(exported.Answers.Single(a => a.QuestionId == "default-bin").Value.GetString(), Is.EqualTo("MAIN/SECOND"));
    }

    [TestCase("automatic", "direct-bins")]
    [TestCase("manual", "staging-tasks")]
    public async Task Unsupported_warehouse_policies_block_without_inventing_settings(string allocation, string receiving)
    {
        var db = contexts.OfType<WarehouseDbContext>().Single();
        db.Add(new WarehouseFacility("MAIN", "Main")); await db.SaveChangesAsync();
        var interview = await WarehouseInterview(allocation, receiving);
        var plan = await Service().Preview(interview.SessionId);
        Assert.That(plan.CanApply, Is.False);
        Assert.That(plan.Changes, Is.Empty);
        Assert.ThrowsAsync<OperationBlockedException>(() => Service().Apply(interview.SessionId, ApplyRequest(plan)));
    }

    [Test]
    public async Task Foreign_or_inactive_default_selection_does_not_pass_warehouse_setup()
    {
        var db = contexts.OfType<WarehouseDbContext>().Single();
        db.AddRange(new WarehouseFacility("MAIN", "Main"), new WarehouseFacility("OTHER", "Other"));
        await db.SaveChangesAsync();
        var foreign = await WarehouseInterview(bin: "OTHER/DEFAULT");
        Assert.That((await Service().Preview(foreign.SessionId)).CanApply, Is.False);
        var owned = await WarehouseInterview();
        var main = await db.Warehouses.SingleAsync(w => w.Code == "MAIN");
        main.Deactivate(); await db.SaveChangesAsync();
        Assert.That((await Service().Preview(owned.SessionId)).CanApply, Is.False);
    }
}
