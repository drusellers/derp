using DERP.Abstractions;
using DERP.GL;
using DERP.Purchasing;
using DERP.Stock;
using DERP.Warehouse;
using Microsoft.EntityFrameworkCore;

namespace DERP.Accounting.Tests;

public sealed partial class PurchasingAccountingTests
{
    private async Task<Bin> ReceivingBins()
    {
        var second = warehouse.AddBin("SECOND", "Second storage bin");
        await contexts.OfType<WarehouseDbContext>().Single().SaveChangesAsync();
        await workflow.SchedulePurchaseOrderLine(Guid.NewGuid(), order.Id, lineId, warehouse.Id, Date);
        return second;
    }

    [Test, Category("WarehouseReceiving")]
    public async Task Two_bin_receipt_has_one_commercial_line_and_one_accrual_and_invoice_match()
    {
        var second = await ReceivingBins();
        var id = Guid.NewGuid();
        var preview = await workflow.ExplainReceiving(order.Id, Date,
            [new(lineId, warehouse.DefaultBinId, 3), new(lineId, second.Id, 7)]);
        Assert.That(preview.Evaluation.Outcome, Is.EqualTo("received"));
        Assert.That(preview.DefinitionVersion, Is.EqualTo(4));
        var receipt = await workflow.ReceivePurchaseOrder(id, order.Id, Date,
            [new(lineId, warehouse.DefaultBinId, 3), new(lineId, second.Id, 7)]);
        var commercial = receipt.Lines.Single();
        Assert.That(commercial.Quantity, Is.EqualTo(10));
        Assert.That(commercial.Amount, Is.EqualTo(50));
        Assert.That(receipt.Total, Is.EqualTo(50));
        Assert.That(commercial.Bins.Count, Is.EqualTo(2));
        Assert.That(commercial.Bins.Sum(b => b.Quantity), Is.EqualTo(commercial.Quantity));
        Assert.That(await Stock.Movements.CountAsync(), Is.EqualTo(2));
        var journal = await Gl.JournalEntries.Include(j => j.Postings).SingleAsync();
        Assert.That(journal.Postings.Sum(p => p.Debit), Is.EqualTo(50));
        Assert.That(journal.Postings.Sum(p => p.Credit), Is.EqualTo(50));
        var replay = await workflow.ReceivePurchaseOrder(id, order.Id, Date,
            [new(lineId, second.Id, 7), new(lineId, warehouse.DefaultBinId, 3)]);
        Assert.That(replay.Lines.Single().Id, Is.EqualTo(commercial.Id));
        Assert.That(replay.Lines.Single().Bins.Select(b => b.StockMovementId), Is.EquivalentTo(commercial.Bins.Select(b => b.StockMovementId)));
        Assert.That((await workflow.OrderLineage(order.Id)).Lines.Single().Received, Is.EqualTo(10));
        var stock = new StockOperations(source, new Actor("purchase-test"), new FixedTime(), new Allow(), eventPublishers: DERP.ApplicationComposition.EventPublisherComposition.Create(new Actor("purchase-test")));
        Assert.That(await stock.OnHand(item.Id, warehouse.DefaultBinId), Is.EqualTo(3));
        Assert.That(await stock.OnHand(item.Id, second.Id), Is.EqualTo(7));
        Assert.That(await Stock.ByWarehouse().Where(q => q.ItemId == item.Id && q.WarehouseId == warehouse.Id).Select(q => q.Quantity).SingleAsync(), Is.EqualTo(10));
        var invoice = await Prepare();
        Assert.That(invoice.Lines.Count, Is.EqualTo(1));
        Assert.That(invoice.Lines.Single().PurchaseReceiptLineId, Is.EqualTo(commercial.Id));
        Assert.That(invoice.Total, Is.EqualTo(50));
        await workflow.PostVendorInvoice(Guid.NewGuid(), invoice.Id, Date);
        Assert.That((await workflow.ReconcileReceiving(Date)).Difference, Is.Zero);
    }

    [Test, Category("WarehouseReceiving")]
    public async Task Bin_splits_do_not_change_penny_extension_rounding()
    {
        var second = await ReceivingBins();
        var pennyOrder = await workflow.CreatePurchaseOrder(Guid.NewGuid(), vendor.Id, Date);
        await workflow.AddPurchaseOrderLine(Guid.NewGuid(), pennyOrder.Id, item.Id, 2, .005m);
        var pennyLine = (await workflow.OrderLineage(pennyOrder.Id)).Lines.Single().OrderLineId;
        await workflow.SubmitAndApprovePurchaseOrder(Guid.NewGuid(), pennyOrder.Id);
        await workflow.SchedulePurchaseOrderLine(Guid.NewGuid(), pennyOrder.Id, pennyLine, warehouse.Id, Date);
        var receipt = await workflow.ReceivePurchaseOrder(Guid.NewGuid(), pennyOrder.Id, Date,
            [new(pennyLine, warehouse.DefaultBinId, 1), new(pennyLine, second.Id, 1)]);
        Assert.That(receipt.Total, Is.EqualTo(.01m), "Round 2 × .005 once, not two separately rounded .01 bin values.");
        Assert.That(receipt.Lines.Single().Amount, Is.EqualTo(.01m));
        var invoice = await workflow.PrepareVendorInvoice(Guid.NewGuid(), pennyOrder.Id, "PENNY", Date, Date.AddDays(30));
        Assert.That(invoice.Total, Is.EqualTo(.01m));
        Assert.That((await Gl.JournalEntries.Include(j => j.Postings).SingleAsync()).Postings.Sum(p => p.Debit), Is.EqualTo(.01m));
    }

    [Test, Category("WarehouseReceiving")]
    public async Task Receiving_requires_an_explicit_schedule_and_bins_from_its_warehouse()
    {
        var second = warehouse.AddBin("SECOND", "Second bin");
        var db = contexts.OfType<WarehouseDbContext>().Single(); await db.SaveChangesAsync();
        Assert.ThrowsAsync<OperationBlockedException>(() => workflow.ReceivePurchaseOrder(Guid.NewGuid(), order.Id, Date,
            [new(lineId, warehouse.DefaultBinId, 1)]));
        await workflow.SchedulePurchaseOrderLine(Guid.NewGuid(), order.Id, lineId, warehouse.Id, Date);
        var other = new WarehouseFacility("OTHER", "Other facility"); db.Add(other); await db.SaveChangesAsync();
        var preview = await workflow.ExplainReceiving(order.Id, Date,
            [new(lineId, warehouse.DefaultBinId, 5), new(lineId, other.DefaultBinId, 5)]);
        Assert.That(preview.Evaluation.Steps.Single(s => s.Id == "schedule").State, Is.EqualTo(DecisionState.Failed));
        Assert.ThrowsAsync<OperationBlockedException>(() => workflow.ReceivePurchaseOrder(Guid.NewGuid(), order.Id, Date,
            [new(lineId, other.DefaultBinId, 1)]));
        second.Deactivate(warehouse); await db.SaveChangesAsync();
        Assert.ThrowsAsync<OperationBlockedException>(() => workflow.ReceivePurchaseOrder(Guid.NewGuid(), order.Id, Date,
            [new(lineId, second.Id, 1)]));
        Assert.That(await Po.Receipts.CountAsync(), Is.Zero);
        Assert.That(await Stock.Movements.CountAsync(), Is.Zero);
        Assert.That(await Gl.JournalEntries.CountAsync(), Is.Zero);
    }

    [Test, Category("WarehouseReceiving")]
    public async Task Late_bin_receipt_failure_rolls_back_both_bins_and_the_single_accrual()
    {
        var second = await ReceivingBins();
        await Po.Database.ExecuteSqlRawAsync("""
            CREATE FUNCTION purchasing.reject_bin() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN RAISE EXCEPTION 'injected bin insert failure'; END $$;
            CREATE TRIGGER reject_bin BEFORE INSERT ON purchasing.purchase_receipt_bins
                FOR EACH ROW EXECUTE FUNCTION purchasing.reject_bin();
            """);
        Assert.ThrowsAsync<DbUpdateException>(() => workflow.ReceivePurchaseOrder(Guid.NewGuid(), order.Id, Date,
            [new(lineId, warehouse.DefaultBinId, 3), new(lineId, second.Id, 7)]));
        Assert.That(await Po.Receipts.CountAsync(), Is.Zero);
        Assert.That(await Po.ReceiptLines.CountAsync(), Is.Zero);
        Assert.That(await Po.ReceiptBins.CountAsync(), Is.Zero);
        Assert.That(await Stock.Movements.CountAsync(), Is.Zero);
        Assert.That(await Gl.JournalEntries.CountAsync(), Is.Zero);
    }

    [Test, Category("WarehouseReceiving")]
    public async Task Concurrent_receipts_cannot_exceed_the_PO_line_and_duplicate_commands_replay()
    {
        var second = await ReceivingBins();
        var id = Guid.NewGuid();
        var duplicates = await Task.WhenAll(
            workflow.ReceivePurchaseOrder(id, order.Id, Date, [new(lineId, warehouse.DefaultBinId, 3), new(lineId, second.Id, 3)]),
            workflow.ReceivePurchaseOrder(id, order.Id, Date, [new(lineId, second.Id, 3), new(lineId, warehouse.DefaultBinId, 3)]));
        Assert.That(duplicates[0].Id, Is.EqualTo(duplicates[1].Id));
        Assert.That(await Po.ReceiptLines.SumAsync(l => l.Quantity), Is.EqualTo(6));
        Assert.ThrowsAsync<OperationBlockedException>(() => workflow.ReceivePurchaseOrder(Guid.NewGuid(), order.Id, Date,
            [new(lineId, second.Id, 5)]));
        var denied = Make(new Deny("Receipt"));
        Assert.ThrowsAsync<UnauthorizedAccessException>(() => denied.ReceivePurchaseOrder(id, order.Id, Date,
            [new(lineId, warehouse.DefaultBinId, 3), new(lineId, second.Id, 3)]));
        Assert.ThrowsAsync<Npgsql.PostgresException>(() => Po.Database.ExecuteSqlRawAsync("UPDATE purchasing.purchase_receipt_bins SET quantity=quantity"));
        Assert.ThrowsAsync<Npgsql.PostgresException>(() => Po.Database.ExecuteSqlRawAsync("TRUNCATE purchasing.purchase_receipt_bins"));
    }
}
