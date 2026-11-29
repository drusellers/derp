using DERP.Abstractions;
using DERP.Planning;
using Microsoft.EntityFrameworkCore;

namespace DERP.Accounting.Tests;

public sealed partial class PurchasingAccountingTests
{
    [Test]
    public async Task Bulk_refresh_validates_entire_manifest_and_replays_independent_receipts()
    {
        await Recommend();
        var bulk = new BulkProposalRefresh(Proposals());
        var valid = new ProposalRefresh(Guid.NewGuid(),item.Id,warehouse.Id,Date);
        var absent = new ProposalRefresh(Guid.NewGuid(),Guid.NewGuid(),warehouse.Id,Date);
        var before = await Planning.Operations.CountAsync();
        Assert.ThrowsAsync<ArgumentException>(() => bulk.Run([valid,valid],false));
        Assert.That(await Planning.Operations.CountAsync(),Is.EqualTo(before));
        var preview = await bulk.Run([valid,absent],true);
        Assert.That(preview.Rows.Select(r => r.Outcome),Is.EqualTo(new[] { "refreshed","not-found" }));
        Assert.That(await Planning.Operations.CountAsync(),Is.EqualTo(before));
        var first = await bulk.Run([valid,absent],false);
        var retry = await bulk.Run([valid,absent],false);
        Assert.That(first.Rows.Select(r => r.Outcome),Is.EqualTo(new[] { "refreshed","not-found" }));
        Assert.That(retry.Rows[0].Result!.ProposalIds,Is.EqualTo(first.Rows[0].Result!.ProposalIds));
        Assert.That(await Planning.Operations.CountAsync(),Is.EqualTo(before+1));
        Assert.That((await bulk.Run([valid with { PlanningDate=Date.AddDays(1) }],false)).Rows[0].Outcome,Is.EqualTo("conflict"));
        Assert.That((await new BulkProposalRefresh(Proposals(new Deny("RefreshPurchaseProposals"))).Run([valid],false)).Rows[0].Outcome,Is.EqualTo("denied"));
    }

    [Test]
    public async Task Bulk_refresh_keeps_successes_when_later_scope_is_blocked_or_infrastructure_interrupts()
    {
        await Recommend();
        var places=contexts.OfType<DERP.Warehouse.WarehouseDbContext>().Single();
        var inactive=new DERP.Warehouse.WarehouseFacility("INACTIVE","Inactive"); inactive.Deactivate(); places.Add(inactive); await places.SaveChangesAsync();
        var valid=new ProposalRefresh(Guid.NewGuid(),item.Id,warehouse.Id,Date);
        var blocked=valid with { CommandId=Guid.NewGuid(),WarehouseId=inactive.Id };
        var before=await Planning.Operations.CountAsync();
        var mixed=await new BulkProposalRefresh(Proposals()).Run([valid,blocked],false);
        Assert.That(mixed.Rows.Select(r=>r.Outcome),Is.EqualTo(new[] { "refreshed","blocked" }));
        Assert.That(await Planning.Operations.CountAsync(),Is.EqualTo(before+1));
        var broken=valid with { CommandId=Guid.NewGuid(),ItemId=Guid.NewGuid() };
        var unattempted=valid with { CommandId=Guid.NewGuid(),ItemId=Guid.NewGuid() };
        var first=valid with { CommandId=Guid.NewGuid() };
        var error=Assert.ThrowsAsync<BulkRefreshInterruptedException>(()=>new BulkProposalRefresh(Proposals(new BrokenInventoryRead(broken.ItemId))).Run([first,broken,unattempted],false));
        Assert.That(error!.Partial.Rows.Select(r=>r.Outcome),Is.EqualTo(new[] { "refreshed","unknown","unattempted" }));
        Assert.That(await Planning.Operations.CountAsync(),Is.EqualTo(before+2));
        Assert.That((await new BulkProposalRefresh(Proposals()).Run([first,broken,unattempted],false)).Rows.Select(r=>r.Outcome),Is.EqualTo(new[] { "refreshed","not-found","not-found" }));
    }
    private sealed class BrokenInventoryRead(Guid id) : IOperationAuthorizer
    {
        public Task<bool> IsAllowed(string operation,Guid resourceId,CancellationToken ct=default) =>
            resourceId==id ? throw new IOException("Simulated infrastructure outage") : Task.FromResult(true);
    }

    [Test]
    public async Task Bulk_refresh_stops_on_interruption_and_reports_unknown_and_unattempted()
    {
        await Recommend();
        var requests = new[] { new ProposalRefresh(Guid.NewGuid(),item.Id,warehouse.Id,Date), new ProposalRefresh(Guid.NewGuid(),Guid.NewGuid(),warehouse.Id,Date) };
        using var cancelled = new CancellationTokenSource(); cancelled.Cancel();
        var ex = Assert.ThrowsAsync<BulkRefreshInterruptedException>(() => new BulkProposalRefresh(Proposals()).Run(requests,false,cancelled.Token));
        Assert.That(ex!.Partial.Rows.Select(r => r.Outcome),Is.EqualTo(new[] { "unknown","unattempted" }));
        // The same child ID remains safe after the ambiguous/aborted request.
        Assert.That((await new BulkProposalRefresh(Proposals()).Run(requests,false)).Rows[0].Outcome,Is.EqualTo("refreshed"));
    }
}
