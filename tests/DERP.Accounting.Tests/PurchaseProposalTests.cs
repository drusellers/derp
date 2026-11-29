using DERP.Abstractions;
using DERP.Planning;
using DERP.Purchasing;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DERP.Accounting.Tests;

public sealed partial class PurchasingAccountingTests
{
    private PurchaseProposalOperations Proposals(IOperationAuthorizer? permissions = null, string actor = "buyer") =>
        new(source, new FixedTime(), new Actor(actor), permissions ?? new Allow());
    private PlanningDbContext Planning => contexts.OfType<PlanningDbContext>().Single();
    private async Task<PurchaseProposal[]> Recommend(decimal quantity = 12)
    {
        await workflow.CancelPurchaseOrder(Guid.NewGuid(), order.Id, "Use proposal buying instead");
        await workflow.SetSupplierItem(vendor.Id, item.Id, 2, 5m, "SUP-ITEM");
        await Demand(quantity);
        await Proposals().Refresh(new(Guid.NewGuid(), item.Id, warehouse.Id, Date));
        return (await Proposals().List(item.Id, warehouse.Id)).ToArray();
    }
    private ProposalConversion Conversion(PurchaseProposal p, decimal? quantity = null, decimal cost = 4) =>
        new(Guid.NewGuid(), item.Id, warehouse.Id, Date, vendor.Id, Date, [new(p.Id, p.Version, quantity ?? p.Remaining, cost)]);

    [Test]
    public async Task Outstanding_work_is_paged_authorized_read_only_and_tracks_partial_conversion()
    {
        await workflow.CancelPurchaseOrder(Guid.NewGuid(), order.Id, "Use proposal work");
        await workflow.SetSupplierItem(vendor.Id, item.Id, 0, 5m, "WORK");
        for (var day = 1; day <= 21; day++) await Demand(2, day);
        await Proposals().Refresh(new(Guid.NewGuid(), item.Id, warehouse.Id, Date));
        var operations = await Planning.Operations.CountAsync();
        var first = await Proposals().OutstandingWork();
        var second = await Proposals().OutstandingWork(2);
        Assert.That(first.Count, Is.EqualTo(21));
        Assert.That(first.Rows.Count, Is.EqualTo(20));
        Assert.That(second.Count, Is.EqualTo(21));
        Assert.That(second.Rows.Count, Is.EqualTo(1));
        Assert.That(first.Rows.Select(p => p.Id).Intersect(second.Rows.Select(p => p.Id)), Is.Empty);
        Assert.That(first.Rows.Select(p => p.NeedDate), Is.Ordered);
        Assert.That(await Planning.Operations.CountAsync(), Is.EqualTo(operations));
        foreach (var denied in new[] { "ReadPlanning", "ReadPurchaseProposal", "ReadStock", "ReadSupplierItems", "ReadOrder", "ReadVendor" })
            Assert.ThrowsAsync<UnauthorizedAccessException>(() => Proposals(new Deny(denied)).OutstandingWork(), denied);
        var proposal = first.Rows[0];
        await Proposals().Convert(Conversion(proposal, 1));
        Assert.That((await Proposals().OutstandingWork()).Rows.Single(p => p.Id == proposal.Id).Remaining, Is.EqualTo(1));
        var current = (await Proposals().Detail(proposal.Id)).Proposal;
        await Proposals().Convert(Conversion(current));
        Assert.That((await Proposals().OutstandingWork()).Count, Is.EqualTo(20));
        await Proposals().Refresh(new(Guid.NewGuid(), item.Id, warehouse.Id, Date));
        Assert.That((await Proposals().OutstandingWork()).Rows.Select(p => p.Id), Does.Not.Contain(proposal.Id));
        Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => Proposals().OutstandingWork(0));
    }

    [Test]
    public async Task Proposal_refresh_is_idempotent_supersedes_without_duplicate_intent_and_retains_evidence()
    {
        var initial = (await Recommend()).Single();
        var command = new ProposalRefresh(Guid.NewGuid(), item.Id, warehouse.Id, Date);
        var first = await Proposals().Refresh(command);
        var retry = await Proposals().Refresh(command);
        Assert.That(retry.ProposalIds, Is.EqualTo(first.ProposalIds));
        Assert.That((await Proposals().List(item.Id, warehouse.Id)).Single().Quantity, Is.EqualTo(12));
        var detail = await Proposals().Detail(initial.Id);
        Assert.That(detail.Proposal.Superseded, Is.True);
        Assert.That(detail.History.Count, Is.EqualTo(2));
        Assert.That(detail.Proposal.Coverage().Single().Quantity, Is.EqualTo(12));
        Assert.That(detail.Proposal.EvidenceJson, Does.Contain("PolicyVersion"));
        Assert.ThrowsAsync<InvalidOperationException>(async () => await Proposals(actor: "other").Refresh(command));
        Assert.ThrowsAsync<InvalidOperationException>(async () => await Proposals().Refresh(command with { PlanningDate = Date.AddDays(1) }));
    }

    [Test]
    public async Task Partial_conversion_is_atomic_explicit_cost_and_retry_safe_and_drafts_cover_pending_intent()
    {
        var proposal = (await Recommend()).Single();
        var request = Conversion(proposal, 5, 3.25m);
        var result = await Proposals().Convert(request);
        Assert.That((await Proposals().Convert(request)).PurchaseOrderId, Is.EqualTo(result.PurchaseOrderId));
        Assert.That((await Proposals().ExplainConversion(request)).Evaluation.Outcome, Is.EqualTo("blocked"), "Old version is stale, unlike command retry.");
        var po = await Po.PurchaseOrders.AsNoTracking().Include(o => o.Lines).SingleAsync(o => o.Id == result.PurchaseOrderId);
        Assert.That(po.Status, Is.EqualTo(PurchaseOrderStatus.Draft));
        Assert.That(po.Lines.Single().UnitCost, Is.EqualTo(3.25m));
        Assert.That(po.Lines.Single().VendorItemNumber, Is.EqualTo("SUP-ITEM"));
        Assert.That((await Proposals().Preview(item.Id, warehouse.Id, Date)).Snapshot.Suppliers.Single().UnitPrice, Is.EqualTo(5));
        Assert.That(po.Lines.Single().Quantity, Is.EqualTo(5));
        Assert.That((await Po.LineSchedules.SingleAsync(s => s.Id == po.Lines.Single().Id)).ExpectedDate, Is.EqualTo(Date.AddDays(3)));
        Assert.That(await Gl.JournalEntries.CountAsync(), Is.Zero);
        Assert.That((await Planner().PreviewShortages(item.Id, warehouse.Id, Date)).Calculation.TotalShortage, Is.EqualTo(12));
        Assert.That((await Proposals().Preview(item.Id, warehouse.Id, Date)).Calculation.TotalShortage, Is.EqualTo(7));
        var detail = await Proposals().Detail(proposal.Id);
        Assert.That(detail.Proposal.Remaining, Is.EqualTo(7));
        Assert.That(detail.Allocations.Single().Quantity, Is.EqualTo(5));
        Assert.That(detail.History.Last().Actor, Is.EqualTo("buyer"));
        await Proposals().Convert(Conversion(detail.Proposal));
        await Proposals().Refresh(new(Guid.NewGuid(), item.Id, warehouse.Id, Date));
        Assert.That(await Proposals().List(item.Id, warehouse.Id), Is.Empty);
        Assert.That(await Planning.Allocations.CountAsync(), Is.EqualTo(2));
        Assert.ThrowsAsync<InvalidOperationException>(async () => await Proposals().Convert(request with { OrderDate = Date.AddDays(1) }));
    }

    [Test]
    public async Task Rejected_cancelled_and_revised_drafts_release_and_reacquire_intent_without_double_counting_accepted_supply()
    {
        var p = (await Recommend()).Single();
        var result = await Proposals().Convert(Conversion(p));
        var id = result.PurchaseOrderId!.Value;
        await workflow.SubmitAndApprovePurchaseOrder(Guid.NewGuid(), id);
        Assert.That((await Proposals().Preview(item.Id, warehouse.Id, Date)).Calculation.TotalShortage, Is.Zero);
        Assert.That((await Proposals().Preview(item.Id, warehouse.Id, Date)).Calculation.UnusedSupply.Sum(s => s.Remaining), Is.Zero);
        await workflow.CancelPurchaseOrder(Guid.NewGuid(), id, "Withdraw commitment");
        await Proposals().Refresh(new(Guid.NewGuid(), item.Id, warehouse.Id, Date));
        var replacement = (await Proposals().List(item.Id, warehouse.Id)).Single();
        Assert.That(replacement.Quantity, Is.EqualTo(12));
        var draft = (await Proposals().Convert(Conversion(replacement))).PurchaseOrderId!.Value;
        var submission = await workflow.SubmitPurchaseOrder(Guid.NewGuid(), draft);
        await workflow.ReturnPurchaseOrder(Guid.NewGuid(), draft, submission.OrderVersion, submission.Id, "Review sourcing");
        vendor.Deactivate(); await contexts.OfType<DERP.Vendors.VendorsDbContext>().Single().SaveChangesAsync();
        Assert.That((await Proposals().Preview(item.Id, warehouse.Id, Date)).Calculation.TotalShortage, Is.EqualTo(12));
        vendor.Activate(); await contexts.OfType<DERP.Vendors.VendorsDbContext>().Single().SaveChangesAsync();
        await workflow.RevisePurchaseOrder(Guid.NewGuid(), draft);
        Assert.That((await Proposals().Preview(item.Id, warehouse.Id, Date)).Calculation.TotalShortage, Is.Zero);
    }

    [Test]
    public async Task Changed_stock_demand_dates_and_versions_block_stale_conversion()
    {
        var p = (await Recommend()).Single();
        var request = Conversion(p);
        Assert.That((await Proposals().ExplainConversion(request)).Evaluation.Outcome, Is.EqualTo("converted"));
        // A different accepted purchase order arrives after the recommendation.
        var incoming = await workflow.CreatePurchaseOrder(Guid.NewGuid(), vendor.Id, Date);
        await workflow.AddPurchaseOrderLine(Guid.NewGuid(), incoming.Id, item.Id, 12, 2);
        var line = (await workflow.OrderLineage(incoming.Id)).Lines.Single().OrderLineId;
        await workflow.SubmitAndApprovePurchaseOrder(Guid.NewGuid(), incoming.Id);
        await workflow.SchedulePurchaseOrderLine(Guid.NewGuid(), incoming.Id, line, warehouse.Id, Date);
        await workflow.ReceivePurchaseOrder(Guid.NewGuid(), incoming.Id, Date, [new(line, warehouse.DefaultBinId, 12)]);
        Assert.ThrowsAsync<OperationBlockedException>(async () => await Proposals().Convert(request));
        Assert.That(await Planning.Allocations.CountAsync(), Is.Zero);
        Assert.That(await Po.PurchaseOrders.CountAsync(o => o.Id == request.CommandId), Is.Zero);
        await Proposals().Refresh(new(Guid.NewGuid(), item.Id, warehouse.Id, Date));
        Assert.That(await Proposals().List(item.Id, warehouse.Id), Is.Empty);
    }

    [Test]
    public async Task Concurrent_buyers_cannot_convert_the_same_recommendation_twice()
    {
        var p = (await Recommend()).Single();
        async Task<bool> Buy()
        {
            try { await Proposals().Convert(Conversion(p)); return true; }
            catch (OperationBlockedException) { return false; }
        }
        var results = await Task.WhenAll(Buy(), Buy());
        Assert.That(results.Count(r => r), Is.EqualTo(1));
        Assert.That(await Planning.Allocations.SumAsync(a => a.Quantity), Is.EqualTo(12));
    }

    [Test]
    public async Task Refresh_racing_conversion_never_leaves_duplicate_buyable_recommendations()
    {
        var p = (await Recommend()).Single();
        async Task Buy() { try { await Proposals().Convert(Conversion(p)); } catch (OperationBlockedException) { } }
        await Task.WhenAll(Buy(), Proposals().Refresh(new(Guid.NewGuid(), item.Id, warehouse.Id, Date)));
        await Proposals().Refresh(new(Guid.NewGuid(), item.Id, warehouse.Id, Date));
        var outstanding = (await Proposals().List(item.Id, warehouse.Id)).Sum(p => p.Remaining);
        Assert.That(outstanding + await Planning.Allocations.SumAsync(a => a.Quantity), Is.EqualTo(12));
    }

    [Test]
    public async Task Incomplete_plan_and_denied_commands_do_not_write_and_previews_explain_permission()
    {
        await Demand(12, schedule: false);
        var r = new ProposalRefresh(Guid.NewGuid(), item.Id, warehouse.Id, Date);
        Assert.That((await Proposals().ExplainRefresh(r)).Evaluation.Outcome, Is.EqualTo("blocked"));
        Assert.ThrowsAsync<OperationBlockedException>(async () => await Proposals().Refresh(r));
        Assert.That(await Planning.Operations.CountAsync(), Is.Zero);
        Assert.That((await Proposals(new Deny("RefreshPurchaseProposals")).ExplainRefresh(r)).Evaluation.Outcome, Is.EqualTo("denied"));
        Assert.ThrowsAsync<UnauthorizedAccessException>(async () => await Proposals(new Deny("RefreshPurchaseProposals")).Refresh(r));
        Assert.ThrowsAsync<UnauthorizedAccessException>(async () => await Proposals(new Deny("ReadOrder")).Preview(item.Id, warehouse.Id, Date));
    }

    [Test]
    public async Task Multiple_demand_lines_share_one_proposal_and_multiple_proposals_share_one_PO()
    {
        var p = (await Recommend(4)).Single();
        await Demand(3, 3);
        await Demand(5, 4);
        await Proposals().Refresh(new(Guid.NewGuid(), item.Id, warehouse.Id, Date));
        var rows = await Proposals().List(item.Id, warehouse.Id);
        Assert.That(rows.Count, Is.EqualTo(2));
        Assert.That(rows[0].Coverage().Count, Is.EqualTo(2));
        var request = new ProposalConversion(Guid.NewGuid(), item.Id, warehouse.Id, Date, vendor.Id, Date,
            rows.Select(p => new ProposalSelection(p.Id, p.Version, p.Remaining, 2)).ToArray());
        var result = await Proposals().Convert(request);
        var po = await Po.PurchaseOrders.Include(o => o.Lines).SingleAsync(o => o.Id == result.PurchaseOrderId);
        Assert.That(po.Lines.Count, Is.EqualTo(2));
        Assert.That(await Planning.Allocations.CountAsync(), Is.EqualTo(2));
        Assert.That((await Proposals().Preview(item.Id, warehouse.Id, Date)).Calculation.TotalShortage, Is.Zero);
    }

    [Test]
    public async Task Evidence_failure_rolls_back_draft_PO_and_all_links_and_same_command_can_be_retried()
    {
        var p = (await Recommend()).Single();
        await using var connection = await source.OpenConnectionAsync();
        await using (var fail = new NpgsqlCommand("""
            CREATE FUNCTION planning.fail_conversion() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN IF NEW.operation = 'ConvertPurchaseProposals' THEN RAISE EXCEPTION 'injected receipt failure'; END IF; RETURN NEW; END $$;
            CREATE TRIGGER fail_conversion BEFORE INSERT ON planning.proposal_operations FOR EACH ROW EXECUTE FUNCTION planning.fail_conversion();
            """, connection)) await fail.ExecuteNonQueryAsync();
        var request = Conversion(p);
        Assert.ThrowsAsync<DbUpdateException>(async () => await Proposals().Convert(request));
        Assert.That(await Po.PurchaseOrders.CountAsync(o => o.Id == request.CommandId), Is.Zero);
        Assert.That(await Planning.Allocations.CountAsync(), Is.Zero);
        Assert.That((await Proposals().Detail(p.Id)).Proposal.ConvertedQuantity, Is.Zero);
        await using (var cleanup = new NpgsqlCommand("DROP TRIGGER fail_conversion ON planning.proposal_operations; DROP FUNCTION planning.fail_conversion();", connection)) await cleanup.ExecuteNonQueryAsync();
        Assert.That((await Proposals().Convert(request)).PurchaseOrderId, Is.Not.Null);
    }

    [Test]
    public async Task Rescheduled_demand_requires_refresh_and_history_does_not_bypass_related_permissions()
    {
        var p = (await Recommend()).Single();
        var link = p.Coverage().Single();
        var sales = new DERP.OrderToCash.SalesAccounting(source, new(Guid.NewGuid(), Guid.NewGuid(), accounts.Cash), new FixedTime(), new Actor("sales"), new Allow());
        await sales.ScheduleOrderLine(Guid.NewGuid(), link.OrderId, link.LineId, warehouse.Id, Date.AddDays(5));
        Assert.ThrowsAsync<OperationBlockedException>(async () => await Proposals().Convert(Conversion(p)));
        Assert.ThrowsAsync<UnauthorizedAccessException>(async () => await Proposals(new Deny("ReadOrder")).Detail(p.Id));
        Assert.ThrowsAsync<UnauthorizedAccessException>(async () => await Proposals(new Deny("ReadVendor")).List(item.Id, warehouse.Id));
        await Proposals().Refresh(new(Guid.NewGuid(), item.Id, warehouse.Id, Date));
        Assert.That((await Proposals().List(item.Id, warehouse.Id)).Single().NeedDate, Is.EqualTo(Date.AddDays(5)));
    }

    [Test]
    public async Task Moved_draft_intent_is_counted_at_its_new_destination_and_flagged_at_its_origin()
    {
        var p = (await Recommend()).Single();
        var result = await Proposals().Convert(Conversion(p));
        var destination = new DERP.Warehouse.WarehouseFacility("Other destination");
        var warehouses = contexts.OfType<DERP.Warehouse.WarehouseDbContext>().Single();
        warehouses.Add(destination); await warehouses.SaveChangesAsync();
        var poLine = await Po.PurchaseOrderLines.SingleAsync(l => l.PurchaseOrderId == result.PurchaseOrderId);
        await workflow.SchedulePurchaseOrderLine(Guid.NewGuid(), result.PurchaseOrderId!.Value, poLine.Id, destination.Id, p.NeedDate);
        var link = p.Coverage().Single();
        var sales = new DERP.OrderToCash.SalesAccounting(source, new(Guid.NewGuid(), Guid.NewGuid(), accounts.Cash), new FixedTime(), new Actor("sales"), new Allow());
        await sales.ScheduleOrderLine(Guid.NewGuid(), link.OrderId, link.LineId, destination.Id, p.NeedDate);
        Assert.That((await Proposals().Preview(item.Id, warehouse.Id, Date)).Snapshot.Issues.Any(i => i.Code == "UnresolvedDraftIntent"), Is.True);
        Assert.That((await Proposals().Preview(item.Id, destination.Id, Date)).Calculation.TotalShortage, Is.Zero);
        await Proposals().Refresh(new(Guid.NewGuid(), item.Id, destination.Id, Date));
        Assert.That(await Proposals().List(item.Id, destination.Id), Is.Empty);
    }

    [Test]
    public async Task Denied_replay_cannot_disclose_receipts_and_decimal_scale_is_not_a_new_request()
    {
        var p = (await Recommend()).Single();
        var request = Conversion(p, 5m, 2m);
        var first = await Proposals().Convert(request);
        Assert.That((await Proposals().Convert(request with { Selections = [new(p.Id, p.Version, 5.0000m, 2.00m)] })).PurchaseOrderId, Is.EqualTo(first.PurchaseOrderId));
        Assert.ThrowsAsync<UnauthorizedAccessException>(async () => await Proposals(new Deny("ConvertPurchaseProposal")).Convert(request));
        Assert.ThrowsAsync<UnauthorizedAccessException>(async () => await Proposals(new Deny("CreatePurchaseOrder")).Convert(request));
        var denied = await Proposals(new Deny("ConvertPurchaseProposal")).ExplainConversion(request);
        Assert.That(denied.Evaluation.Outcome, Is.EqualTo("denied"));
        Assert.That(denied.Evaluation.Steps.Skip(1).All(s => s.State == DecisionState.NotEvaluated), Is.True);
    }

    [Test]
    public async Task Deployment_guards_retain_original_evidence_allocations_and_operation_history()
    {
        var p = (await Recommend()).Single();
        await Proposals().Convert(Conversion(p));
        await using var connection = await source.OpenConnectionAsync();
        foreach (var sql in new[] { "DELETE FROM planning.purchase_proposals", "TRUNCATE planning.proposal_allocations",
            "UPDATE planning.proposal_operations SET actor = 'rewrite'", "UPDATE planning.purchase_proposals SET quantity = quantity + 1" })
        {
            await using var cmd = new NpgsqlCommand(sql, connection);
            Assert.ThrowsAsync<PostgresException>(async () => await cmd.ExecuteNonQueryAsync());
        }
        var tracked = await Planning.Proposals.SingleAsync();
        tracked.Version = Guid.NewGuid();
        Assert.ThrowsAsync<InvalidOperationException>(async () => await Planning.SaveChangesAsync());
    }

    [Test]
    public async Task Buyer_exceptions_surface_excess_supply_without_changing_accepted_commercial_terms()
    {
        var p = (await Recommend()).Single();
        var result = await Proposals().Convert(Conversion(p));
        await workflow.SubmitAndApprovePurchaseOrder(Guid.NewGuid(), result.PurchaseOrderId!.Value);
        var demand = p.Coverage().Single();
        var sales = new DERP.OrderToCash.SalesAccounting(source, new(Guid.NewGuid(), Guid.NewGuid(), accounts.Cash), new FixedTime(), new Actor("sales"), new Allow());
        await sales.CancelOrder(Guid.NewGuid(), demand.OrderId, "Customer withdrew");
        var plan = await Proposals().Preview(item.Id, warehouse.Id, Date);
        Assert.That(plan.Exceptions.Single().Quantity, Is.EqualTo(12));
        await Proposals().Refresh(new(Guid.NewGuid(), item.Id, warehouse.Id, Date));
        Assert.That((await Po.PurchaseOrders.AsNoTracking().Include(o => o.Lines).SingleAsync(o => o.Id == result.PurchaseOrderId)).Lines.Single().Quantity, Is.EqualTo(12));
    }
}
