using DERP.Abstractions;
using DERP.Inventory;
using DERP.Purchasing;
using DERP.ProcureToPay;
using Microsoft.EntityFrameworkCore;

namespace DERP.Accounting.Tests;

public sealed partial class PurchasingAccountingTests
{
    [Test]
    public async Task Purchase_prices_default_override_and_replay_without_repricing_or_replacing_SKU()
    {
        await workflow.SetSupplierItem(vendor.Id, item.Id, 0, 12.3456m, "ORIGINAL");
        var draft = await workflow.CreatePurchaseOrder(Guid.NewGuid(), vendor.Id, Date);
        var command = Guid.NewGuid();
        var preview = await workflow.ExplainPurchaseOrderLineEdit(draft.Id, item.Id, null, 2, null);
        var first = await workflow.AddPurchaseOrderLine(command, draft.Id, item.Id, 2);
        Assert.That(first.Evaluation().Steps, Is.EqualTo(preview.Evaluation.Steps));
        var line = await Po.PurchaseOrderLines.AsNoTracking().SingleAsync(l => l.PurchaseOrderId == draft.Id);
        Assert.That(line.UnitCost, Is.EqualTo(12.3456m));
        Assert.That(line.VendorItemNumber, Is.EqualTo("ORIGINAL"));
        await workflow.SetSupplierItem(vendor.Id, item.Id, 0, 99, "REPLACEMENT");
        Assert.That((await workflow.AddPurchaseOrderLine(command, draft.Id, item.Id, 2)).Id, Is.EqualTo(first.Id));
        await workflow.ChangePurchaseOrderLine(Guid.NewGuid(), draft.Id, line.Id, 3, 0);
        line = await Po.PurchaseOrderLines.AsNoTracking().SingleAsync(l => l.Id == line.Id);
        Assert.That(line.UnitCost, Is.Zero);
        await workflow.ChangePurchaseOrderLine(Guid.NewGuid(), draft.Id, line.Id, 3);
        line = await Po.PurchaseOrderLines.AsNoTracking().SingleAsync(l => l.Id == line.Id);
        Assert.That(line.UnitCost, Is.EqualTo(99));
        Assert.That(line.VendorItemNumber, Is.EqualTo("ORIGINAL"));
        await workflow.SubmitAndApprovePurchaseOrder(Guid.NewGuid(), draft.Id);
        Assert.ThrowsAsync<OperationBlockedException>(async () =>
            await workflow.ChangePurchaseOrderLine(Guid.NewGuid(), draft.Id, line.Id, 4, 1));
        Assert.That(PurchasingAccounting.OperationGraph("AddPurchaseOrderLine", 2).Version, Is.EqualTo(2));
        Assert.That(PurchasingAccounting.OperationGraph("SubmitPurchaseOrder", 3).Version, Is.EqualTo(3));
    }

    [Test]
    public async Task Missing_supplier_link_blocks_new_lines_and_rejects_legacy_draft_submission()
    {
        var unlisted = new Item("Not supplied");
        var inventory = contexts.OfType<InventoryDbContext>().Single();
        inventory.Add(unlisted); await inventory.SaveChangesAsync();
        var draft = await workflow.CreatePurchaseOrder(Guid.NewGuid(), vendor.Id, Date);
        var preview = await workflow.ExplainPurchaseOrderLineEdit(draft.Id, unlisted.Id, null, 1, 7);
        Assert.That(preview.Evaluation.Steps.Single(s => s.Id == "supplier").State, Is.EqualTo(DecisionState.Failed));
        Assert.ThrowsAsync<OperationBlockedException>(async () =>
            await workflow.AddPurchaseOrderLine(Guid.NewGuid(), draft.Id, unlisted.Id, 1, 7));
        // Simulate a pre-feature draft that has never had a sourcing relationship.
        var legacy = await Po.PurchaseOrders.Include(o => o.Lines).SingleAsync(o => o.Id == draft.Id);
        legacy.AddLine(unlisted.Id, 1, 7); await Po.SaveChangesAsync();
        var submission = Assert.ThrowsAsync<OperationBlockedException>(() => workflow.SubmitPurchaseOrder(Guid.NewGuid(), draft.Id))!;
        Assert.That(submission.Evaluation.Steps.Single(s => s.Id == "supplier").State, Is.EqualTo(DecisionState.Failed));
        Assert.That((await Po.PurchaseOrders.AsNoTracking().SingleAsync(o => o.Id == draft.Id)).Status, Is.EqualTo(PurchaseOrderStatus.Draft));
    }
}
