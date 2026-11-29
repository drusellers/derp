using DERP.Planning;

namespace DERP.Planning.Tests;

public sealed class InventoryPlanningRowTests
{
    private static InventoryPlanningRow Row() => new(Guid.NewGuid(),"ITEM","Item","EA",Guid.NewGuid(),"MAIN","Main",true,
        0,0,0,0,0,0,null,true,[],[]);

    [Test]
    public void Physical_shortage_remains_an_exception_when_drafts_cover_buying_need()
    {
        var row=Row() with { Demand=5, PhysicalShortage=5, DraftIntent=5, BuyingNeed=0 };
        Assert.That(row.HasException,Is.True);
        Assert.That(row.CanRefresh,Is.True);
    }
    [Test]
    public void Complete_zero_need_scopes_can_supersede_obsolete_recommendations_but_inactive_or_incomplete_cannot()
    {
        Assert.That(Row().CanRefresh,Is.True);
        Assert.That((Row() with { IsComplete=false }).CanRefresh,Is.False);
        Assert.That((Row() with { WarehouseActive=false,Demand=2 }).HasException,Is.True);
        Assert.That((Row() with { WarehouseActive=false }).CanRefresh,Is.False);
        Assert.That((Row() with { Exceptions=[new("ExcessBuyingIntent",Guid.NewGuid(),2,"Review intent")] }).HasException,Is.True);
    }
    [Test]
    public void Bulk_manifest_rejects_empty_duplicate_scopes_duplicate_commands_and_over_limit_before_execution()
    {
        var first=new ProposalRefresh(Guid.NewGuid(),Guid.NewGuid(),Guid.NewGuid(),new(2026,10,20));
        Assert.Throws<ArgumentException>(()=>BulkProposalRefresh.Validate([]));
        Assert.Throws<ArgumentException>(()=>BulkProposalRefresh.Validate([first,first with { CommandId=Guid.NewGuid() }]));
        Assert.Throws<ArgumentException>(()=>BulkProposalRefresh.Validate([first,first with { ItemId=Guid.NewGuid() }]));
        Assert.Throws<ArgumentException>(()=>BulkProposalRefresh.Validate([first with { WarehouseId=Guid.Empty }]));
        Assert.Throws<ArgumentException>(()=>BulkProposalRefresh.Validate(Enumerable.Range(0,101).Select(_=>first with { CommandId=Guid.NewGuid(),ItemId=Guid.NewGuid() }).ToArray()));
    }
}
