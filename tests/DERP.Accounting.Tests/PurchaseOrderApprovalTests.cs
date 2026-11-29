using DERP.Abstractions;
using DERP.Purchasing;
using DERP.ProcureToPay;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace DERP.Accounting.Tests;

public sealed partial class PurchasingAccountingTests
{
    private sealed class DenyApproval : IOperationAuthorizer
    {
        public Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken cancellationToken = default) =>
            Task.FromResult(operation != "ApprovePurchaseOrder");
    }

    [Test]
    public async Task Order_approval_migration_retains_accepted_content_and_refuses_pending_downgrade()
    {
        var id = Guid.NewGuid();
        await workflow.CreatePurchaseOrder(id, vendor.Id, Date);
        await workflow.AddPurchaseOrderLine(Guid.NewGuid(), id, item.Id, 1, 10);
        var submitted = await workflow.SubmitPurchaseOrder(Guid.NewGuid(), id);
        var migrator = Po.GetService<IMigrator>();
        var previous = Po.Database.GetMigrations().Reverse().Skip(1).First();
        Assert.ThrowsAsync<Npgsql.PostgresException>(() => migrator.MigrateAsync(previous));
        var approved = await workflow.ApprovePurchaseOrder(Guid.NewGuid(), id, submitted.OrderVersion, submitted.Id);
        var receipts = (await workflow.OrderHistory(id)).Select(h => (h.Id, h.OrderVersion, h.TraceJson)).ToArray();
        await migrator.MigrateAsync(previous);
        await migrator.MigrateAsync();
        Assert.That((await workflow.OrderHistory(id)).Select(h => (h.Id, h.OrderVersion, h.TraceJson)), Is.EqualTo(receipts));
        Assert.That((await Po.PurchaseOrders.AsNoTracking().SingleAsync(o => o.Id == id)).Version, Is.EqualTo(approved.OrderVersion));
    }

    [Test]
    public async Task Order_approval_is_separately_authorized_even_on_receipt_replay()
    {
        var id = Guid.NewGuid();
        await workflow.CreatePurchaseOrder(id, vendor.Id, Date);
        await workflow.AddPurchaseOrderLine(Guid.NewGuid(), id, item.Id, 1, 10);
        var submitted = await workflow.SubmitPurchaseOrder(Guid.NewGuid(), id);
        var denied = Make(new DenyApproval());
        Assert.That((await denied.ExplainOrder(id, "ApprovePurchaseOrder")).Evaluation.Outcome, Is.EqualTo("denied"));
        var command = Guid.NewGuid();
        Assert.ThrowsAsync<UnauthorizedAccessException>(() => denied.ApprovePurchaseOrder(command, id, submitted.OrderVersion, submitted.Id));
        await workflow.ApprovePurchaseOrder(command, id, submitted.OrderVersion, submitted.Id);
        Assert.ThrowsAsync<UnauthorizedAccessException>(() => denied.ApprovePurchaseOrder(command, id, submitted.OrderVersion, submitted.Id));
    }

    [Test]
    public async Task Order_approval_history_failure_rolls_back_the_decision()
    {
        var id = Guid.NewGuid();
        await workflow.CreatePurchaseOrder(id, vendor.Id, Date);
        await workflow.AddPurchaseOrderLine(Guid.NewGuid(), id, item.Id, 1, 10);
        var submitted = await workflow.SubmitPurchaseOrder(Guid.NewGuid(), id);
        await Po.Database.ExecuteSqlRawAsync("""
            CREATE FUNCTION purchasing.fail_order_review() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN RAISE EXCEPTION 'test review receipt failure'; END $$;
            CREATE TRIGGER fail_order_review BEFORE INSERT ON purchasing.purchase_operations
            FOR EACH ROW EXECUTE FUNCTION purchasing.fail_order_review();
            """);
        Assert.ThrowsAsync<DbUpdateException>(() => workflow.ApprovePurchaseOrder(Guid.NewGuid(), id, submitted.OrderVersion, submitted.Id));
        var pending = await Po.PurchaseOrders.AsNoTracking().SingleAsync(o => o.Id == id);
        Assert.That(pending.Status, Is.EqualTo(PurchaseOrderStatus.PendingApproval));
        Assert.That(pending.Version, Is.EqualTo(submitted.OrderVersion));
        Assert.That((await workflow.OrderHistory(id)).Count(h => h.Operation == "ApprovePurchaseOrder"), Is.Zero);
    }

    [Test]
    public async Task Order_approval_waits_records_decisions_and_rejects_stale_submission_replays()
    {
        var id = Guid.NewGuid();
        await workflow.CreatePurchaseOrder(id, vendor.Id, Date);
        await workflow.AddPurchaseOrderLine(Guid.NewGuid(), id, item.Id, 1, 10);
        var submitted = await workflow.SubmitPurchaseOrder(Guid.NewGuid(), id);
        Assert.That(submitted.Outcome, Is.EqualTo("submitted"));
        Assert.That(submitted.After, Is.EqualTo(PurchaseOrderStatus.PendingApproval));
        Assert.That(submitted.EvidenceJson, Does.Contain("SubmissionContentVersion"));
        Assert.That((await workflow.ExplainOrder(id, "ApprovePurchaseOrder")).Evaluation.Outcome, Is.EqualTo("accepted"));
        Assert.ThrowsAsync<OperationBlockedException>(() => workflow.PrepareVendorInvoice(Guid.NewGuid(), id, "NO-APPROVAL", Date, Date)); 
        Assert.ThrowsAsync<ArgumentException>(() => workflow.ReturnPurchaseOrder(Guid.NewGuid(), id, submitted.OrderVersion, submitted.Id, " "));
        var returned = await workflow.ReturnPurchaseOrder(Guid.NewGuid(), id, submitted.OrderVersion, submitted.Id, "Correct quantity");
        Assert.That(returned.Outcome, Is.EqualTo("returned"));
        await workflow.RevisePurchaseOrder(Guid.NewGuid(), id);
        var next = await workflow.SubmitPurchaseOrder(Guid.NewGuid(), id);
        Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => workflow.ApprovePurchaseOrder(Guid.NewGuid(), id, submitted.OrderVersion, submitted.Id));
        Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => workflow.ApprovePurchaseOrder(Guid.NewGuid(), id, next.OrderVersion, submitted.Id));
        var command = Guid.NewGuid();
        var accepted = await workflow.ApprovePurchaseOrder(command, id, next.OrderVersion, next.Id);
        Assert.That(accepted.After, Is.EqualTo(PurchaseOrderStatus.Accepted));
        Assert.That((await workflow.ApprovePurchaseOrder(command, id, next.OrderVersion, next.Id)).Id, Is.EqualTo(accepted.Id));
        Assert.ThrowsAsync<InvalidOperationException>(() => workflow.ApprovePurchaseOrder(command, id, accepted.OrderVersion, next.Id));
        Assert.That(await Gl.JournalEntries.CountAsync(), Is.Zero);
        Assert.That((await workflow.OrderHistory(id)).Count(h => h.Outcome == "accepted"), Is.EqualTo(1));
    }

    [Test]
    public async Task Order_approval_rechecks_current_party_policy_and_withdrawal_unfreezes_the_draft()
    {
        var id = Guid.NewGuid();
        await workflow.CreatePurchaseOrder(id, vendor.Id, Date);
        await workflow.AddPurchaseOrderLine(Guid.NewGuid(), id, item.Id, 1, 10);
        var submitted = await workflow.SubmitPurchaseOrder(Guid.NewGuid(), id);
        vendor.Deactivate();
        await contexts.OfType<DERP.Vendors.VendorsDbContext>().Single().SaveChangesAsync();
        Assert.ThrowsAsync<OperationBlockedException>(() => workflow.ApprovePurchaseOrder(Guid.NewGuid(), id, submitted.OrderVersion, submitted.Id));
        Assert.That(await Po.PurchaseOrders.AsNoTracking().Where(o => o.Id == id).Select(o => o.Status).SingleAsync(), Is.EqualTo(PurchaseOrderStatus.PendingApproval));
        var withdrawn = await workflow.WithdrawPurchaseOrder(Guid.NewGuid(), id, submitted.OrderVersion, submitted.Id);
        Assert.That(withdrawn.After, Is.EqualTo(PurchaseOrderStatus.Draft));
        await workflow.AddPurchaseOrderLine(Guid.NewGuid(), id, item.Id, 1, 5);
    }

    [Test]
    public async Task Order_approval_concurrent_reviewers_have_one_winner()
    {
        var id = Guid.NewGuid();
        await workflow.CreatePurchaseOrder(id, vendor.Id, Date);
        await workflow.AddPurchaseOrderLine(Guid.NewGuid(), id, item.Id, 1, 10);
        var submitted = await workflow.SubmitPurchaseOrder(Guid.NewGuid(), id);
        async Task<bool> Review(bool approve)
        {
            try
            {
                if (approve) await workflow.ApprovePurchaseOrder(Guid.NewGuid(), id, submitted.OrderVersion, submitted.Id);
                else await workflow.ReturnPurchaseOrder(Guid.NewGuid(), id, submitted.OrderVersion, submitted.Id, "Review correction");
                return true;
            }
            catch (DbUpdateConcurrencyException) { return false; }
        }
        var results = await Task.WhenAll(Review(true), Review(false));
        Assert.That(results.Count(r => r), Is.EqualTo(1));
        Assert.That((await workflow.OrderHistory(id)).Count(h => h.Operation is "ApprovePurchaseOrder" or "ReturnPurchaseOrder"), Is.EqualTo(1));
    }

    [Test]
    public async Task Order_editor_save_is_atomic_versioned_and_blocks_pending_content_edits()
    {
        var id = Guid.NewGuid();
        await workflow.CreatePurchaseOrder(id, vendor.Id, Date);
        var draft = await Po.PurchaseOrders.AsNoTracking().SingleAsync(o => o.Id == id);
        var saved = await workflow.SavePurchaseOrderDraft(Guid.NewGuid(), id, draft.Version, Date.AddDays(1),  [new(null, item.Id, 2, 12)]);
        var after = await Po.PurchaseOrders.AsNoTracking().Include(o => o.Lines).SingleAsync(o => o.Id == id);
        Assert.That(after.OrderDate, Is.EqualTo(Date.AddDays(1)));
        Assert.That(after.Lines.Single().Quantity, Is.EqualTo(2));
        Assert.That(after.Version, Is.Not.EqualTo(draft.Version));
        Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => workflow.SavePurchaseOrderDraft(Guid.NewGuid(), id, draft.Version, Date, []));
        Assert.ThrowsAsync<OperationBlockedException>(() => workflow.SavePurchaseOrderDraft(Guid.NewGuid(), id, saved.OrderVersion, Date, [new(null, Guid.NewGuid(), 1, 1)]));
        Assert.That((await Po.PurchaseOrders.AsNoTracking().Include(o => o.Lines).SingleAsync(o => o.Id == id)).Lines.Single().Id, Is.EqualTo(after.Lines.Single().Id));
        await workflow.SubmitPurchaseOrder(Guid.NewGuid(), id);
        var pending = await Po.PurchaseOrders.AsNoTracking().SingleAsync(o => o.Id == id);
        Assert.ThrowsAsync<OperationBlockedException>(() => workflow.SavePurchaseOrderDraft(Guid.NewGuid(), id, pending.Version, Date, []));
    }
}
