using DERP.Abstractions;
using DERP.Payables;
using Microsoft.EntityFrameworkCore;

using DERP.OrderToCash;
using DERP.ProcureToPay;

namespace DERP.Accounting.Tests;

public sealed partial class PurchasingAccountingTests
{
    [TestCase(1, false)]
    [TestCase(2, false)]
    [TestCase(1, true)]
    [TestCase(2, true)]
    public async Task Split_matching_cannot_spend_last_penny_and_strand_remaining_quantity(decimal split, bool mixed)
    {
        var po = await workflow.CreatePurchaseOrder(Guid.NewGuid(), vendor.Id, Date);
        await workflow.AddPurchaseOrderLine(Guid.NewGuid(), po.Id, item.Id, 3, 0.0033m);
        if (mixed) await workflow.AddPurchaseOrderLine(Guid.NewGuid(), po.Id, item.Id, 1, 5);
        var lines = (await workflow.OrderLineage(po.Id)).Lines;
        var line = lines[0].OrderLineId;
        await workflow.SubmitAndApprovePurchaseOrder(Guid.NewGuid(), po.Id);
        foreach (var selectedLine in lines)
            await workflow.SchedulePurchaseOrderLine(Guid.NewGuid(), po.Id, selectedLine.OrderLineId, warehouse.Id, Date);
        var receipt = await workflow.ReceivePurchaseOrder(Guid.NewGuid(), po.Id, Date,
            lines.Select(l => new ReceivingSelection(l.OrderLineId, warehouse.DefaultBinId, l.Ordered)).ToArray());
        Assert.That(receipt.Total, Is.EqualTo(mixed ? 5.01m : 0.01m));
        var selection = new Dictionary<Guid, decimal> { [receipt.Lines.Single(l => l.PurchaseOrderLineId == line).Id] = split };
        if (mixed) selection.Add(receipt.Lines.Single(l => l.PurchaseOrderLineId != line).Id, 1);
        var preview = await workflow.ExplainPreparation(po.Id, "PENNY", Date, Date, selection);
        Assert.That(preview.Evaluation.Outcome, Is.EqualTo("blocked"));
        Assert.That(preview.Evaluation.Steps.Single(s => s.Id == "rounding").State, Is.EqualTo(DecisionState.Failed));
        var error = Assert.ThrowsAsync<OperationBlockedException>(async () =>
            await workflow.PrepareVendorInvoice(Guid.NewGuid(), po.Id, "PENNY", Date, Date, selection));
        Assert.That(error!.Operation, Is.EqualTo("PrepareVendorInvoice"));
        Assert.That(await Ap.Invoices.CountAsync(), Is.Zero);
        // Consolidating all remaining quantity is safe and clears both quantity and accrual.
        var invoice = await workflow.PrepareVendorInvoice(Guid.NewGuid(), po.Id, "PENNY", Date, Date);
        await workflow.PostVendorInvoice(Guid.NewGuid(), invoice.Id, Date);
        await workflow.ClosePurchaseOrder(Guid.NewGuid(), po.Id);
        Assert.That((await workflow.ReceivedNotInvoiced(Date)).Lines.Sum(l => l.UninvoicedQuantity), Is.Zero);
        Assert.That((await workflow.ReconcileReceiving(Date)).Difference, Is.Zero);
    }

    [Test]
    public async Task Read_only_users_get_denied_previews_without_execution_or_downstream_fact_access()
    {
        var reader = Make(new ReadOnly());
        var preview = await reader.ExplainOrder(order.Id, "SubmitPurchaseOrder");
        AssertPreview(preview, order.Id, "SubmitPurchaseOrder", "denied");
        Assert.That(preview.Evaluation.Steps.Skip(1).All(s => s.State == DecisionState.NotEvaluated), Is.True);
        Assert.That((await reader.OrderActions(order.Id)).All(p => p.Evaluation.Outcome == "denied"), Is.True);
        AssertPreview(await reader.ExplainReceiving(order.Id, Date, [new(lineId, warehouse.DefaultBinId, 10)]), order.Id, "ReceivePurchaseOrder", "denied");
        AssertPreview(await reader.ExplainPreparation(order.Id, "VIEW", Date, Date), order.Id, "PrepareVendorInvoice", "denied");
        Assert.That(await Po.Receipts.CountAsync(), Is.Zero);
        Assert.That(await Po.Operations.CountAsync(), Is.EqualTo(4));
        Assert.ThrowsAsync<UnauthorizedAccessException>(async () => await reader.SubmitPurchaseOrder(Guid.NewGuid(), order.Id));
        Assert.ThrowsAsync<UnauthorizedAccessException>(async () => await Make(new Deny("ReadPurchaseOrder")).ExplainOrder(order.Id, "SubmitPurchaseOrder"));
        // Secondary Stock permissions are represented by the authorization gate as well.
        Assert.That((await Make(new Deny("Receipt")).ExplainReceiving(order.Id, Date, [new(lineId, warehouse.DefaultBinId, 10)])).Evaluation.Outcome,
            Is.EqualTo("denied"));
        var receipt = await Receive();
        var invoice = await Prepare();
        var payment = await workflow.RecordVendorPayment(Guid.NewGuid(), vendor.Id, Date, 20, "Bank");
        AssertPreview(await reader.ExplainInvoice(invoice.Id, "PostVendorInvoice", Date), invoice.Id, "PostVendorInvoice", "denied");
        AssertPreview(await reader.ExplainPayment(payment.Id, Date), payment.Id, "PostVendorPayment", "denied");
        var application = await reader.ExplainApplication(invoice.Id, payment.Id, 1, Date);
        AssertPreview(application, invoice.Id, "ApplyVendorPayment", "denied");
        Assert.That(application.RelatedVersions[payment.Id], Is.EqualTo(payment.Version));
        Assert.That(await Gl.JournalEntries.CountAsync(), Is.EqualTo(1), "Only the actual receiving command posts anything.");
    }

    [Test]
    public async Task Inspection_does_not_wait_for_command_locks_on_po_or_posting_accounts()
    {
        await Receive();
        var invoice = await Prepare();
        var payment = await workflow.RecordVendorPayment(Guid.NewGuid(), vendor.Id, Date, 20, "Bank");
        await using var connection = await source.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        var ids = new[] { accounts.Inventory, accounts.ReceivedNotInvoiced, accounts.Payables, accounts.Cash };
        await using (var command = new Npgsql.NpgsqlCommand("SELECT id FROM purchasing.purchase_orders WHERE id = @id FOR UPDATE", connection, transaction))
        {
            command.Parameters.AddWithValue("id", order.Id);
            await command.ExecuteNonQueryAsync();
        }
        await using (var command = new Npgsql.NpgsqlCommand("SELECT id FROM gl.accounts WHERE id = ANY(@ids) FOR UPDATE", connection, transaction))
        {
            command.Parameters.AddWithValue("ids", ids);
            await command.ExecuteNonQueryAsync();
        }
        // Incorrect FOR UPDATE/SHARE inspection queries would wait until this transaction ends.
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await workflow.ExplainOrder(order.Id, "ClosePurchaseOrder", timeout.Token);
        await workflow.OrderActions(order.Id, timeout.Token);
        await workflow.ExplainReceiving(order.Id, Date, [new(lineId, warehouse.DefaultBinId, 1)], timeout.Token);
        await workflow.ExplainPreparation(order.Id, "VIEW", Date, Date, ct: timeout.Token);
        await workflow.ExplainInvoice(invoice.Id, "PostVendorInvoice", Date, timeout.Token);
        await workflow.ExplainPayment(payment.Id, Date, timeout.Token);
        await workflow.OrderLineage(order.Id, timeout.Token);
        Assert.That(await Gl.JournalEntries.CountAsync(), Is.EqualTo(1));
    }

    [Test]
    public async Task Graph_identity_version_and_outcomes_agree_between_preview_execution_and_history()
    {
        await EnsureReceiptSchedule();
        var preview = await workflow.ExplainReceiving(order.Id, Date, [new(lineId, warehouse.DefaultBinId, 10)]);
        AssertPreview(preview, order.Id, "ReceivePurchaseOrder", "received");
        await Receive();
        var history = (await workflow.OrderHistory(order.Id)).Last();
        Assert.That(history.DefinitionVersion, Is.EqualTo(preview.DefinitionVersion));
        Assert.That(history.Evaluation().GraphId, Is.EqualTo(preview.GraphId));
        Assert.That(history.Evaluation().Steps.SequenceEqual(preview.Evaluation.Steps), Is.True);
        var invoice = await Prepare();
        await workflow.PostVendorInvoice(Guid.NewGuid(), invoice.Id, Date);
        foreach (var entry in await workflow.PayablesHistory(invoice.Id))
        {
            Assert.That(entry.DefinitionVersion, Is.EqualTo(entry.Operation == "PostVendorInvoice" ? 4 : 3));
            Assert.That(entry.Evaluation().DefinitionVersion, Is.EqualTo(entry.DefinitionVersion));
            Assert.That(entry.Evaluation().GraphId, Is.EqualTo(entry.Operation));
        }
        foreach (var operation in PurchasingAccounting.Operations)
        {
            Assert.That(operation.Graph!.Evaluate(_ => false).Outcome, Is.EqualTo("denied"));
            var legacy = PurchasingAccounting.OperationGraph(operation.Verb, 1);
            Assert.That(legacy.Version, Is.EqualTo(1));
            if (operation.Verb == "PrepareExpenseBill")
                Assert.That(legacy.Evaluate(_ => true).Outcome, Is.EqualTo("prepared"));
            else if (operation.Verb == "AssignOrderPayment")
                Assert.That(legacy.Evaluate(_ => true).Outcome, Is.EqualTo("assigned"));
            else if (operation.Verb == "SchedulePurchaseOrderLine")
                Assert.That(legacy.Evaluate(_ => true).Outcome, Is.EqualTo("scheduled"));
            else if (operation.Verb is "ApprovePurchaseOrder" or "ReturnPurchaseOrder" or "WithdrawPurchaseOrder" or "SavePurchaseOrderDraft")
                Assert.That(legacy.Nodes.First().Id, Is.EqualTo("permitted"));
            else
            {
                Assert.That(legacy.Nodes.Any(n => n.Id is "permitted" or "rounding"), Is.False);
                Assert.That(legacy.ToMermaid(), Does.Not.Contain("Permission denied"));
            }
        }
        var oldMatching = PurchasingAccounting.OperationGraph("PrepareVendorInvoice", 1);
        Assert.That(oldMatching.Evaluate(_ => true).Outcome, Is.EqualTo("ready"));
        Assert.That(PurchasingAccounting.OperationGraph("PrepareVendorInvoice").Nodes.Any(n => n.Id == "rounding"), Is.True);
        Assert.Throws<ArgumentException>(() => PurchasingAccounting.OperationGraph("PrepareVendorInvoice", 99));
    }

    private static void AssertPreview(OperationPreview preview, Guid resourceId, string verb, string outcome)
    {
        Assert.That(preview.ResourceId, Is.EqualTo(resourceId));
        Assert.That(preview.Version, Is.Not.EqualTo(Guid.Empty));
        Assert.That(preview.EvaluatedAt, Is.EqualTo(Now));
        Assert.That(preview.Operation, Is.EqualTo(verb));
        Assert.That(preview.GraphId, Is.EqualTo(verb));
        Assert.That(preview.DefinitionVersion, Is.EqualTo(PurchasingAccounting.OperationGraph(verb).Version));
        Assert.That(preview.Evaluation.Outcome, Is.EqualTo(outcome));
    }

    private sealed class ReadOnly : IOperationAuthorizer
    {
        public Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken cancellationToken = default) =>
            Task.FromResult(operation.StartsWith("Read", StringComparison.Ordinal));
    }
}
