using DERP.Abstractions;
using DERP.Sales;
using DERP.OrderToCash;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace DERP.Accounting.Tests;

public sealed partial class SalesAccountingTests
{
    private sealed class DenyApproval : IOperationAuthorizer
    {
        public Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken cancellationToken = default) =>
            Task.FromResult(operation != "ApproveOrder");
    }

    [Test]
    public async Task Order_approval_migration_retains_accepted_content_and_refuses_pending_downgrade()
    {
        var id = Guid.NewGuid();
        await workflow.CreateOrder(Guid.NewGuid(), id, customer.Id, Date);
        await workflow.AddOrderLine(Guid.NewGuid(), id, item.Id, 1, 10);
        var submitted = await workflow.SubmitOrder(Guid.NewGuid(), id);
        var migrator = Sales.GetService<IMigrator>();
        var previous = Sales.Database.GetMigrations().Reverse().Skip(1).First();
        Assert.ThrowsAsync<Npgsql.PostgresException>(() => migrator.MigrateAsync(previous));
        var approved = await workflow.ApproveOrder(Guid.NewGuid(), id, submitted.OrderVersion, submitted.Id);
        var receipts = (await workflow.OrderHistory(id)).Select(h => (h.Id, h.OrderVersion, h.TraceJson)).ToArray();
        await migrator.MigrateAsync(previous);
        await migrator.MigrateAsync();
        Assert.That((await workflow.OrderHistory(id)).Select(h => (h.Id, h.OrderVersion, h.TraceJson)), Is.EqualTo(receipts));
        Assert.That((await Sales.SalesOrders.AsNoTracking().SingleAsync(o => o.Id == id)).Version, Is.EqualTo(approved.OrderVersion));
    }

    [Test]
    public async Task Order_approval_is_separately_authorized_even_on_receipt_replay()
    {
        var id = Guid.NewGuid();
        await workflow.CreateOrder(Guid.NewGuid(), id, customer.Id, Date);
        await workflow.AddOrderLine(Guid.NewGuid(), id, item.Id, 1, 10);
        var submitted = await workflow.SubmitOrder(Guid.NewGuid(), id);
        var denied = new SalesAccounting(source, accounts, new FixedTime(), new Actor(), new DenyApproval(), eventPublishers: DERP.ApplicationComposition.EventPublisherComposition.Create(new Actor()));
        Assert.That((await denied.ExplainOrder(id, "ApproveOrder")).Evaluation.Outcome, Is.EqualTo("denied"));
        var command = Guid.NewGuid();
        Assert.ThrowsAsync<UnauthorizedAccessException>(() => denied.ApproveOrder(command, id, submitted.OrderVersion, submitted.Id));
        await workflow.ApproveOrder(command, id, submitted.OrderVersion, submitted.Id);
        Assert.ThrowsAsync<UnauthorizedAccessException>(() => denied.ApproveOrder(command, id, submitted.OrderVersion, submitted.Id));
    }

    [Test]
    public async Task Order_approval_history_failure_rolls_back_the_decision()
    {
        var id = Guid.NewGuid();
        await workflow.CreateOrder(Guid.NewGuid(), id, customer.Id, Date);
        await workflow.AddOrderLine(Guid.NewGuid(), id, item.Id, 1, 10);
        var submitted = await workflow.SubmitOrder(Guid.NewGuid(), id);
        await Sales.Database.ExecuteSqlRawAsync("""
            CREATE FUNCTION sales.fail_order_review() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN RAISE EXCEPTION 'test review receipt failure'; END $$;
            CREATE TRIGGER fail_order_review BEFORE INSERT ON sales.order_operations
            FOR EACH ROW EXECUTE FUNCTION sales.fail_order_review();
            """);
        Assert.ThrowsAsync<DbUpdateException>(() => workflow.ApproveOrder(Guid.NewGuid(), id, submitted.OrderVersion, submitted.Id));
        var pending = await Sales.SalesOrders.AsNoTracking().SingleAsync(o => o.Id == id);
        Assert.That(pending.Status, Is.EqualTo(OrderStatus.PendingApproval));
        Assert.That(pending.Version, Is.EqualTo(submitted.OrderVersion));
        Assert.That((await workflow.OrderHistory(id)).Count(h => h.Operation == "ApproveOrder"), Is.Zero);
    }

    [Test]
    public async Task Order_approval_waits_records_decisions_and_rejects_stale_submission_replays()
    {
        var id = Guid.NewGuid();
        await workflow.CreateOrder(Guid.NewGuid(), id, customer.Id, Date);
        await workflow.AddOrderLine(Guid.NewGuid(), id, item.Id, 1, 10);
        var submitted = await workflow.SubmitOrder(Guid.NewGuid(), id);
        Assert.That(submitted.Outcome, Is.EqualTo("submitted"));
        Assert.That(submitted.After, Is.EqualTo(OrderStatus.PendingApproval));
        Assert.That(submitted.EvidenceJson, Does.Contain("SubmissionContentVersion"));
        Assert.That((await workflow.ExplainOrder(id, "ApproveOrder")).Evaluation.Outcome, Is.EqualTo("accepted"));
        Assert.ThrowsAsync<OperationBlockedException>(() => workflow.PrepareInvoice(Guid.NewGuid(), id, Date, Date)); 
        Assert.ThrowsAsync<ArgumentException>(() => workflow.ReturnOrder(Guid.NewGuid(), id, submitted.OrderVersion, submitted.Id, " "));
        var returned = await workflow.ReturnOrder(Guid.NewGuid(), id, submitted.OrderVersion, submitted.Id, "Correct quantity");
        Assert.That(returned.Outcome, Is.EqualTo("returned"));
        await workflow.ReviseOrder(Guid.NewGuid(), id);
        var next = await workflow.SubmitOrder(Guid.NewGuid(), id);
        Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => workflow.ApproveOrder(Guid.NewGuid(), id, submitted.OrderVersion, submitted.Id));
        Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => workflow.ApproveOrder(Guid.NewGuid(), id, next.OrderVersion, submitted.Id));
        var command = Guid.NewGuid();
        var accepted = await workflow.ApproveOrder(command, id, next.OrderVersion, next.Id);
        Assert.That(accepted.After, Is.EqualTo(OrderStatus.Accepted));
        Assert.That((await workflow.ApproveOrder(command, id, next.OrderVersion, next.Id)).Id, Is.EqualTo(accepted.Id));
        Assert.ThrowsAsync<InvalidOperationException>(() => workflow.ApproveOrder(command, id, accepted.OrderVersion, next.Id));
        Assert.That(await Gl.JournalEntries.CountAsync(), Is.Zero);
        Assert.That((await workflow.OrderHistory(id)).Count(h => h.Outcome == "accepted"), Is.EqualTo(1));
    }

    [Test]
    public async Task Order_approval_rechecks_current_party_policy_and_withdrawal_unfreezes_the_draft()
    {
        var id = Guid.NewGuid();
        await workflow.CreateOrder(Guid.NewGuid(), id, customer.Id, Date);
        await workflow.AddOrderLine(Guid.NewGuid(), id, item.Id, 1, 10);
        var submitted = await workflow.SubmitOrder(Guid.NewGuid(), id);
        customer.Deactivate();
        await contexts.OfType<DERP.Customers.CustomersDbContext>().Single().SaveChangesAsync();
        Assert.ThrowsAsync<OperationBlockedException>(() => workflow.ApproveOrder(Guid.NewGuid(), id, submitted.OrderVersion, submitted.Id));
        Assert.That(await Sales.SalesOrders.AsNoTracking().Where(o => o.Id == id).Select(o => o.Status).SingleAsync(), Is.EqualTo(OrderStatus.PendingApproval));
        var withdrawn = await workflow.WithdrawOrder(Guid.NewGuid(), id, submitted.OrderVersion, submitted.Id);
        Assert.That(withdrawn.After, Is.EqualTo(OrderStatus.Draft));
        await workflow.AddOrderLine(Guid.NewGuid(), id, item.Id, 1, 5);
    }

    [Test]
    public async Task Order_approval_concurrent_reviewers_have_one_winner()
    {
        var id = Guid.NewGuid();
        await workflow.CreateOrder(Guid.NewGuid(), id, customer.Id, Date);
        await workflow.AddOrderLine(Guid.NewGuid(), id, item.Id, 1, 10);
        var submitted = await workflow.SubmitOrder(Guid.NewGuid(), id);
        async Task<bool> Review(bool approve)
        {
            try
            {
                if (approve) await workflow.ApproveOrder(Guid.NewGuid(), id, submitted.OrderVersion, submitted.Id);
                else await workflow.ReturnOrder(Guid.NewGuid(), id, submitted.OrderVersion, submitted.Id, "Review correction");
                return true;
            }
            catch (DbUpdateConcurrencyException) { return false; }
        }
        var results = await Task.WhenAll(Review(true), Review(false));
        Assert.That(results.Count(r => r), Is.EqualTo(1));
        Assert.That((await workflow.OrderHistory(id)).Count(h => h.Operation is "ApproveOrder" or "ReturnOrder"), Is.EqualTo(1));
    }

    [Test]
    public async Task Order_editor_save_is_atomic_versioned_and_blocks_pending_content_edits()
    {
        var id = Guid.NewGuid();
        await workflow.CreateOrder(Guid.NewGuid(), id, customer.Id, Date);
        var draft = await Sales.SalesOrders.AsNoTracking().SingleAsync(o => o.Id == id);
        var saved = await workflow.SaveOrderDraft(Guid.NewGuid(), id, draft.Version, Date.AddDays(1), "PO-EDIT",  [new(null, item.Id, 2, 12)]);
        var after = await Sales.SalesOrders.AsNoTracking().Include(o => o.Lines).SingleAsync(o => o.Id == id);
        Assert.That(after.OrderDate, Is.EqualTo(Date.AddDays(1)));
        Assert.That(after.Lines.Single().Quantity, Is.EqualTo(2));
        Assert.That(after.Version, Is.Not.EqualTo(draft.Version));
        Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => workflow.SaveOrderDraft(Guid.NewGuid(), id, draft.Version, Date, null, []));
        Assert.ThrowsAsync<ArgumentException>(() => workflow.SaveOrderDraft(Guid.NewGuid(), id, saved.OrderVersion, Date, null, [new(null, Guid.NewGuid(), 1, 1)]));
        Assert.That((await Sales.SalesOrders.AsNoTracking().Include(o => o.Lines).SingleAsync(o => o.Id == id)).Lines.Single().Id, Is.EqualTo(after.Lines.Single().Id));
        await workflow.SubmitOrder(Guid.NewGuid(), id);
        var pending = await Sales.SalesOrders.AsNoTracking().SingleAsync(o => o.Id == id);
        Assert.ThrowsAsync<OperationBlockedException>(() => workflow.SaveOrderDraft(Guid.NewGuid(), id, pending.Version, Date, null, []));
    }
}
