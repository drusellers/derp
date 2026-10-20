using DERP.Abstractions;
using DERP.Receivables;
using DERP.Sales;
using Microsoft.EntityFrameworkCore;

using DERP.OrderToCash;
using DERP.ProcureToPay;

namespace DERP.Accounting.Tests;

public sealed partial class SalesAccountingTests
{
    private SalesDbContext Sales => contexts.OfType<SalesDbContext>().Single();

    [Test]
    public async Task Customer_purchase_order_number_is_persisted_and_part_of_command_identity_and_evidence()
    {
        var id = Guid.NewGuid();
        var command = Guid.NewGuid();
        var created = await workflow.CreateOrder(command, id, customer.Id, Date, "  PO-Ab/123  ");
        Assert.That((await Sales.SalesOrders.AsNoTracking().SingleAsync(o => o.Id == id)).CustomerPurchaseOrderNumber,
            Is.EqualTo("PO-Ab/123"));
        Assert.That(created.EvidenceJson, Does.Contain("PO-Ab/123"));
        Assert.That((await workflow.CreateOrder(command, id, customer.Id, Date, "PO-Ab/123")).Id, Is.EqualTo(created.Id));
        Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await workflow.CreateOrder(command, id, customer.Id, Date, "OTHER"));
        Assert.ThrowsAsync<ArgumentException>(async () =>
            await workflow.CreateOrder(Guid.NewGuid(), Guid.NewGuid(), customer.Id, Date, new string('A', 51)));
    }

    [Test]
    public async Task Rejection_revision_and_acceptance_keep_versioned_history_and_retries()
    {
        var id = Guid.NewGuid();
        await workflow.CreateOrder(Guid.NewGuid(), id, customer.Id, Date);
        var submitId = Guid.NewGuid();
        var rejected = await workflow.SubmitOrder(submitId, id);
        Assert.That(rejected.Outcome, Is.EqualTo("rejected"));
        Assert.That(rejected.After, Is.EqualTo(OrderStatus.Rejected));
        Assert.That(rejected.Evaluation().Steps.Single(s => s.Id == "has_lines").State, Is.EqualTo(DecisionState.Failed));
        Assert.That((await workflow.SubmitOrder(submitId, id)).Id, Is.EqualTo(rejected.Id));
        await workflow.ReviseOrder(Guid.NewGuid(), id);
        await workflow.AddOrderLine(Guid.NewGuid(), id, item.Id, 1, 50);
        var preview = await workflow.ExplainOrder(id, "SubmitOrder");
        Assert.That(preview.Evaluation.Outcome, Is.EqualTo("accepted"));
        Assert.That((await Sales.SalesOrders.AsNoTracking().SingleAsync(o => o.Id == id)).Status, Is.EqualTo(OrderStatus.Draft));
        Assert.That((await workflow.SubmitOrder(Guid.NewGuid(), id)).After, Is.EqualTo(OrderStatus.Accepted));
        Assert.That((await workflow.OrderHistory(id)).Count, Is.EqualTo(5));
        Assert.That((await workflow.OrderHistory(id)).All(h => h.Actor == "accounting-test" && h.DefinitionVersion == (h.Operation == "SubmitOrder" ? 3 : 1)), Is.True);
        Assert.That((await workflow.SubmitOrder(Guid.NewGuid(), id)).Outcome, Is.EqualTo("blocked"));
        Assert.CatchAsync<InvalidOperationException>(async () => await workflow.SubmitOrder(submitId, order.Id));
    }

    [Test]
    public async Task Inactive_customer_rejects_submission_but_unknown_facts_never_accept()
    {
        var id = Guid.NewGuid();
        await workflow.CreateOrder(Guid.NewGuid(), id, customer.Id, Date);
        await workflow.AddOrderLine(Guid.NewGuid(), id, item.Id, 1, 50);
        customer.Deactivate();
        await contexts.OfType<DERP.Customers.CustomersDbContext>().Single().SaveChangesAsync();
        var result = await workflow.SubmitOrder(Guid.NewGuid(), id);
        Assert.That(result.Outcome, Is.EqualTo("rejected"));
        Assert.That(result.Evaluation().Steps.Single(s => s.Id == "customer_active").State, Is.EqualTo(DecisionState.Failed));
        Assert.That(result.Evaluation().Steps.Single(s => s.Id == "has_lines").State, Is.EqualTo(DecisionState.NotEvaluated));
        Assert.CatchAsync<InvalidOperationException>(async () => await workflow.PrepareInvoice(Guid.NewGuid(), id, Date, Date));
    }

    [Test]
    public async Task Cancelled_draft_retains_source_history_and_releases_quantities()
    {
        var invoice = await Prepare();
        var before = await workflow.OrderLineage(order.Id);
        Assert.That(before.Lines.Single().Reserved, Is.EqualTo(2));
        Assert.That(before.Billing, Is.EqualTo("NotInvoiced"));
        Assert.That((await workflow.CancelOrder(Guid.NewGuid(), order.Id, "Withdrawn")).Outcome, Is.EqualTo("blocked"));
        var command = Guid.NewGuid();
        await workflow.CancelDraftInvoice(command, invoice.Id, "Entered in error");
        await workflow.CancelDraftInvoice(command, invoice.Id, "Entered in error");
        Assert.CatchAsync<InvalidOperationException>(async () => await workflow.CancelDraftInvoice(command, invoice.Id, "Different reason"));
        Assert.CatchAsync<InvalidOperationException>(async () => await workflow.PostInvoice(invoice.Id, Date));
        Assert.CatchAsync<InvalidOperationException>(async () => await workflow.PrepareInvoice(invoice.Id, order.Id, Date, Date.AddDays(30)));
        var after = await workflow.OrderLineage(order.Id);
        Assert.That(after.Lines.Single().Available, Is.EqualTo(2));
        Assert.That(after.Invoices.Single().Status, Is.EqualTo(DocumentStatus.Cancelled));
        var replacement = await Prepare();
        await workflow.PostInvoice(replacement.Id, Date);
        Assert.That((await workflow.OrderLineage(order.Id)).Invoices.Count, Is.EqualTo(2));
    }

    [Test]
    public async Task Closing_requires_billing_and_shipping_not_settlement_and_lineage_links_receipt_journals()
    {
        Assert.That((await workflow.CloseOrder(Guid.NewGuid(), order.Id)).Outcome, Is.EqualTo("blocked"));
        var invoice = await Prepare();
        Assert.That((await workflow.CloseOrder(Guid.NewGuid(), order.Id)).Outcome, Is.EqualTo("blocked"));
        var journal = await workflow.PostInvoice(invoice.Id, Date);
        Assert.That((await workflow.CloseOrder(Guid.NewGuid(), order.Id)).Outcome, Is.EqualTo("blocked"));
        var location = await SeedShippingStock(2);
        await workflow.ShipOrder(Guid.NewGuid(), order.Id, Date, [new(line.Id, location.Id, 2)]);
        Assert.That((await workflow.CloseOrder(Guid.NewGuid(), order.Id)).After, Is.EqualTo(OrderStatus.Closed));
        Assert.CatchAsync<InvalidOperationException>(async () => await Prepare());
        var receipt = await Pay();
        await workflow.ApplyReceipt(Guid.NewGuid(), invoice.Id, receipt.Id, 40, Date);
        var flow = await workflow.OrderLineage(order.Id);
        Assert.Multiple(() =>
        {
            Assert.That(flow.Lifecycle, Is.EqualTo(OrderStatus.Closed));
            Assert.That(flow.Billing, Is.EqualTo("FullyInvoiced"));
            Assert.That(flow.Settlement, Is.EqualTo("PartiallySettled"));
            Assert.That(flow.Invoices.Single().Remaining, Is.EqualTo(60));
            Assert.That(flow.Invoices.Single().JournalId, Is.EqualTo(journal));
            Assert.That(flow.Invoices.Single().Applications.Single().ReceiptJournalId, Is.Not.Null);
        });
    }

    [Test]
    public async Task Authorization_is_explicit_and_applies_even_to_retries_and_read_models()
    {
        var denied = new SalesAccounting(source, accounts, new FixedTime(), new Actor(), new DenyOperations());
        Assert.ThrowsAsync<UnauthorizedAccessException>(async () => await denied.SubmitOrder(Guid.NewGuid(), order.Id));
        Assert.ThrowsAsync<UnauthorizedAccessException>(async () => await denied.OrderLineage(order.Id));
        Assert.ThrowsAsync<UnauthorizedAccessException>(async () => await denied.OrderHistory(order.Id));
        var invoice = await Prepare();
        Assert.ThrowsAsync<UnauthorizedAccessException>(async () => await denied.PrepareInvoice(invoice.Id, order.Id, Date, Date.AddDays(30)));
        Assert.ThrowsAsync<UnauthorizedAccessException>(async () => await denied.PostInvoice(invoice.Id, Date));
        Assert.That(await Gl.JournalEntries.CountAsync(), Is.Zero);
    }

    [Test]
    public async Task Accepted_content_and_history_cannot_be_tampered_with_through_ef()
    {
        Sales.ChangeTracker.Clear();
        var stored = await Sales.SalesOrders.Include(o => o.Lines).SingleAsync();
        Sales.Entry(stored.Lines.Single()).Property(l => l.Quantity).CurrentValue = 3;
        Assert.CatchAsync<InvalidOperationException>(async () => await Sales.SaveChangesAsync());
        Sales.ChangeTracker.Clear();
        Sales.Remove(await Sales.SalesOrders.SingleAsync());
        Assert.CatchAsync<InvalidOperationException>(async () => await Sales.SaveChangesAsync());
        Sales.ChangeTracker.Clear();
        Sales.Remove(await Sales.Operations.SingleAsync());
        Assert.CatchAsync<InvalidOperationException>(async () => await Sales.SaveChangesAsync());
    }

    [Test]
    public async Task Submission_and_history_are_atomic_when_history_insert_fails()
    {
        var id = Guid.NewGuid();
        await workflow.CreateOrder(Guid.NewGuid(), id, customer.Id, Date);
        await workflow.AddOrderLine(Guid.NewGuid(), id, item.Id, 1, 50);
        await Sales.Database.ExecuteSqlRawAsync("""
            CREATE FUNCTION sales.reject_history() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN RAISE EXCEPTION 'test history failure'; END $$;
            CREATE TRIGGER reject_history BEFORE INSERT ON sales.order_operations
            FOR EACH ROW EXECUTE FUNCTION sales.reject_history();
            """);
        Assert.ThrowsAsync<DbUpdateException>(async () => await workflow.SubmitOrder(Guid.NewGuid(), id));
        Assert.That((await Sales.SalesOrders.AsNoTracking().SingleAsync(o => o.Id == id)).Status, Is.EqualTo(OrderStatus.Draft));
        Assert.That(await Sales.Operations.CountAsync(o => o.SalesOrderId == id), Is.EqualTo(2));
    }

    [Test]
    public async Task Concurrent_submission_retries_produce_one_receipt()
    {
        var id = Guid.NewGuid();
        await workflow.CreateOrder(Guid.NewGuid(), id, customer.Id, Date);
        await workflow.AddOrderLine(Guid.NewGuid(), id, item.Id, 1, 50);
        var commandId = Guid.NewGuid();
        var results = await Task.WhenAll(workflow.SubmitOrder(commandId, id), workflow.SubmitOrder(commandId, id));
        Assert.That(results.Select(r => r.Id), Is.All.EqualTo(commandId));
        Assert.That(await Sales.Operations.CountAsync(o => o.Id == commandId), Is.EqualTo(1));
    }

    [Test]
    public async Task Cancellation_and_posting_race_cannot_create_a_posted_cancelled_invoice()
    {
        var invoice = await Prepare();
        var results = await Task.WhenAll(
            Capture(async () => await workflow.CancelDraftInvoice(Guid.NewGuid(), invoice.Id, "Withdrawn")),
            Capture(async () => await workflow.PostInvoice(invoice.Id, Date)));
        Assert.That(results.Count(r => r is null), Is.EqualTo(1));
        var stored = await Rm.Invoices.AsNoTracking().SingleAsync();
        Assert.That(await Gl.JournalEntries.CountAsync(), Is.EqualTo(stored.Status == DocumentStatus.Posted ? 1 : 0));
    }

    [Test]
    public async Task Previews_and_action_discovery_share_execution_definitions_without_mutating_documents()
    {
        var actions = await workflow.OrderActions(order.Id);
        Assert.That(actions.Single(a => a.Operation == "SubmitOrder").Evaluation.Outcome, Is.EqualTo("blocked"));
        Assert.That(actions.Single(a => a.Operation == "PrepareInvoice").Evaluation.Outcome, Is.EqualTo("prepared"));
        Assert.That(await Rm.Invoices.CountAsync(), Is.Zero);
        var invoice = await Prepare();
        var posting = await workflow.ExplainInvoice(invoice.Id, "PostInvoice");
        Assert.That(posting.Evaluation.Outcome, Is.EqualTo("posted"));
        Assert.That((await Rm.Invoices.AsNoTracking().SingleAsync()).Status, Is.EqualTo(DocumentStatus.Draft));
        await workflow.PostInvoice(invoice.Id, Date);
        var history = await workflow.OrderHistory(order.Id);
        Assert.That(history.Last().Evaluation(), Is.EqualTo(posting.Evaluation).Using<DecisionEvaluation>((a, b) =>
            a!.Outcome == b!.Outcome && a.Steps.SequenceEqual(b.Steps)));
        Assert.That(history.Select(h => h.Sequence), Is.Ordered.Ascending);
        Assert.That((await workflow.ExplainPreparation(order.Id)).Evaluation.Outcome, Is.EqualTo("blocked"));
    }

    [Test]
    public void Every_discovered_verb_exports_its_executable_graph()
    {
        foreach (var operation in SalesAccounting.Operations)
        {
            Assert.That(operation.Graph, Is.Not.Null);
            Assert.That(operation.Graph!.Id, Is.EqualTo(operation.Verb));
            Assert.That(operation.Graph.Evaluate(_ => false).Outcome, Is.EqualTo("denied"));
            Assert.That(operation.Graph.ToMermaid(), Does.StartWith("flowchart TD"));
        }
    }

    [Test]
    public async Task Zero_total_draft_can_be_cancelled_and_released_but_not_posted()
    {
        var id = Guid.NewGuid();
        await workflow.CreateOrder(Guid.NewGuid(), id, customer.Id, Date);
        await workflow.AddOrderLine(Guid.NewGuid(), id, item.Id, 1, 0);
        await workflow.SubmitOrder(Guid.NewGuid(), id);
        var invoice = await workflow.PrepareInvoice(Guid.NewGuid(), id, Date, Date);
        var preview = await workflow.ExplainInvoice(invoice.Id, "PostInvoice");
        Assert.That(preview.Evaluation.Outcome, Is.EqualTo("blocked"));
        Assert.CatchAsync<InvalidOperationException>(async () => await workflow.PostInvoice(invoice.Id, Date));
        await workflow.CancelDraftInvoice(Guid.NewGuid(), invoice.Id, "No charge");
        Assert.That((await workflow.OrderLineage(id)).Lines.Single().Available, Is.EqualTo(1));
    }

    [Test]
    public async Task Invoice_retry_distinguishes_remaining_quantity_request_from_explicit_selection()
    {
        var invoice = await Prepare();
        Assert.CatchAsync<InvalidOperationException>(async () => await workflow.PrepareInvoice(invoice.Id, order.Id, Date, Date.AddDays(30),
            new Dictionary<Guid, decimal> { [line.Id] = 2 }));
        Assert.That((await PrepareWithSameId()).Id, Is.EqualTo(invoice.Id));
        Task<Invoice> PrepareWithSameId() => workflow.PrepareInvoice(invoice.Id, order.Id, Date, Date.AddDays(30));
    }

    [Test]
    public async Task Cancelling_order_and_preparing_invoice_cannot_leave_a_cancelled_order_with_active_billing()
    {
        await Task.WhenAll(
            Capture(async () => await workflow.CancelOrder(Guid.NewGuid(), order.Id, "Withdrawn")),
            Capture(async () => await Prepare()));
        var stored = await Sales.SalesOrders.AsNoTracking().SingleAsync();
        var hasInvoice = await Rm.Invoices.AnyAsync(i => i.Status != DocumentStatus.Cancelled);
        Assert.That(stored.Status == OrderStatus.Cancelled && hasInvoice, Is.False);
        Assert.That(stored.Status == OrderStatus.Cancelled || hasInvoice, Is.True);
    }

    private sealed class DenyOperations : IOperationAuthorizer
    {
        public Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken cancellationToken = default) => Task.FromResult(false);
    }
}
