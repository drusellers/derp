using DERP.GL;
using DERP.Payables;
using DERP.Purchasing;
using Microsoft.EntityFrameworkCore;

namespace DERP.ProcureToPay;

public sealed record OpenVendorInvoice(Guid InvoiceId, string Number, string VendorInvoiceNumber, DateOnly DueDate, decimal Original, decimal Remaining);
public sealed record UnappliedVendorPayment(Guid PaymentId, string Number, decimal Original, decimal Remaining);
public sealed record VendorStatement(IReadOnlyList<OpenVendorInvoice> Invoices, IReadOnlyList<UnappliedVendorPayment> Payments)
{
    public decimal Balance => Invoices.Sum(i => i.Remaining) - Payments.Sum(p => p.Remaining);
}
public sealed record PurchasingReconciliation(DateOnly AsOf, decimal Subledger, decimal GeneralLedger)
{
    public decimal Difference => Subledger - GeneralLedger;
}
public sealed record ReceiptAccrual(Guid ReceiptId, Guid ReceiptLineId, Guid OrderLineId, decimal ReceivedQuantity, decimal InvoicedQuantity,
    decimal ReceivedValue, decimal InvoicedValue)
{
    public decimal UninvoicedQuantity => ReceivedQuantity - InvoicedQuantity;
    public decimal UninvoicedValue => ReceivedValue - InvoicedValue;
}
public sealed record ReceivingStatement(DateOnly AsOf, IReadOnlyList<ReceiptAccrual> Lines)
{
    public decimal Balance => Lines.Sum(l => l.UninvoicedValue);
}
public sealed record ReceivingReconciliation(ReceivingStatement Statement, PurchasingReconciliation Reconciliation);
public sealed record PurchaseLineProgress(Guid OrderLineId, decimal Ordered, decimal Received, decimal ReservedForInvoice, decimal Invoiced);
public sealed record VendorApplicationLink(Guid Id, Guid PaymentId, string PaymentNumber, Guid? PaymentJournalId, decimal Amount, DateOnly Date);
public sealed record VendorInvoiceLink(Invoice Invoice, IReadOnlyList<VendorApplicationLink> Applications)
{
    public decimal Applied => Applications.Sum(a => a.Amount);
    public decimal? Remaining => Invoice.Status == DocumentStatus.Posted ? Invoice.Total - Applied : null;
}
public sealed record PurchaseFlow(Guid OrderId, string Number, PurchaseOrderStatus Lifecycle, string Receiving, string Billing, string Settlement,
    IReadOnlyList<PurchaseLineProgress> Lines, IReadOnlyList<PurchaseReceipt> Receipts, IReadOnlyList<VendorInvoiceLink> Invoices);

public sealed partial class PurchasingAccounting
{
    public Task<VendorStatement> Statement(Guid vendorId, DateOnly asOf, CancellationToken ct = default) => Run(async s =>
    {
        await Require("VendorStatement",vendorId,ct);
        var ap = s.Payables;
        var invoices = await ap.Invoices.Where(i => i.VendorId == vendorId && i.Status == DocumentStatus.Posted && i.AccountingDate <= asOf)
            .OrderBy(i => i.DueDate).ThenBy(i => i.Number).Select(i => new OpenVendorInvoice(i.Id,i.Number,i.VendorInvoiceNumber,i.DueDate,i.Total,
                i.Total - ap.Applications.Where(a => a.InvoiceId == i.Id && a.ApplicationDate <= asOf).Sum(a => a.Amount))).ToListAsync(ct);
        var payments = await ap.Payments.Where(p => p.VendorId == vendorId && p.Status == DocumentStatus.Posted && p.AccountingDate <= asOf)
            .OrderBy(p => p.Number).Select(p => new UnappliedVendorPayment(p.Id,p.Number,p.Amount,
                p.Amount - ap.Applications.Where(a => a.PaymentId == p.Id && a.ApplicationDate <= asOf).Sum(a => a.Amount))).ToListAsync(ct);
        return new VendorStatement(invoices.Where(i => i.Remaining != 0).ToArray(),payments.Where(p => p.Remaining != 0).ToArray());
    },ct);
    public Task<PurchasingReconciliation> Reconcile(DateOnly asOf, CancellationToken ct = default) => Run(async s =>
    {
        await Require("ReconcilePayables",Guid.Empty,ct);
        var billed = await s.Payables.Invoices.Where(i => i.Status == DocumentStatus.Posted && i.AccountingDate <= asOf).SumAsync(i => i.Total,ct);
        var paid = await s.Payables.Payments.Where(p => p.Status == DocumentStatus.Posted && p.AccountingDate <= asOf).SumAsync(p => p.Amount,ct);
        return new PurchasingReconciliation(asOf,billed-paid,await LiabilityBalance(s,accounts.Payables,asOf,ct));
    },ct);
    private static Task<decimal> LiabilityBalance(PurchasingSession s, Guid accountId, DateOnly asOf, CancellationToken ct) =>
        s.Gl.Postings.Where(p => p.AccountId == accountId && s.Gl.JournalEntries.Any(j => j.Id == p.JournalEntryId && j.Status == JournalEntryStatus.Posted && j.AccountingDate <= asOf))
            .SumAsync(p => p.Credit-p.Debit,ct);
    private static async Task<ReceivingStatement> ReceivingReport(PurchasingSession s, DateOnly asOf, CancellationToken ct)
    {
        var receipts = await s.Purchasing.Receipts.Where(r => r.AccountingDate <= asOf).Include(r => r.Lines).ToListAsync(ct);
        var billed = await s.Payables.InvoiceLines.Where(l => s.Payables.Invoices.Any(i => i.Id == l.InvoiceId && i.Status == DocumentStatus.Posted && i.AccountingDate <= asOf)).ToListAsync(ct);
        return new ReceivingStatement(asOf,receipts.SelectMany(r => r.Lines.Select(l => new ReceiptAccrual(r.Id,l.Id,l.PurchaseOrderLineId,l.Quantity,
            billed.Where(b => b.PurchaseReceiptLineId == l.Id).Sum(b => b.Quantity),l.Amount,billed.Where(b => b.PurchaseReceiptLineId == l.Id).Sum(b => b.Amount)))).ToArray());
    }
    public Task<ReceivingStatement> ReceivedNotInvoiced(DateOnly asOf, CancellationToken ct = default) => Run(async s =>
    {
        await Require("ReconcileReceiving",Guid.Empty,ct);
        return await ReceivingReport(s,asOf,ct);
    },ct);
    /// <summary>Detail and GL comparison from one serializable snapshot.</summary>
    public Task<ReceivingReconciliation> ReceivingInquiry(DateOnly asOf, CancellationToken ct = default) => Run(async s =>
    {
        await Require("ReconcileReceiving", Guid.Empty, ct);
        var statement = await ReceivingReport(s, asOf, ct);
        return new ReceivingReconciliation(statement,
            new PurchasingReconciliation(asOf, statement.Balance, await LiabilityBalance(s, accounts.ReceivedNotInvoiced, asOf, ct)));
    }, ct);

    public Task<PurchasingReconciliation> ReconcileReceiving(DateOnly asOf, CancellationToken ct = default) => Run(async s =>
    {
        await Require("ReconcileReceiving",Guid.Empty,ct);
        return new PurchasingReconciliation(asOf,(await ReceivingReport(s,asOf,ct)).Balance,await LiabilityBalance(s,accounts.ReceivedNotInvoiced,asOf,ct));
    },ct);
    public Task<PurchaseFlow> OrderLineage(Guid orderId, CancellationToken ct = default) => Run(async s =>
    {
        await Require("ReadPurchaseOrder",orderId,ct);
        var order = await InspectOrder(s,orderId,ct);
        var receipts = await s.Purchasing.Receipts.Where(r => r.PurchaseOrderId == orderId).Include(r => r.Lines).ThenInclude(l => l.Bins).OrderBy(r => r.Number).ToListAsync(ct);
        foreach (var receipt in receipts)
        {
            await Require("ReadPurchaseReceipt",receipt.Id,ct);
            foreach (var line in receipt.Lines)
            {
                await Require("ReadStock",line.ItemId,ct); await Require("ReadStock",line.WarehouseId,ct);
                foreach (var bin in line.Bins) await Require("ReadStock", bin.BinId, ct);
            }
        }
        var invoices = await s.Payables.Invoices.Where(i => i.PurchaseOrderId == orderId).Include(i => i.Lines).OrderBy(i => i.Number).ToListAsync(ct);
        foreach (var invoice in invoices) await Require("ReadVendorInvoice",invoice.Id,ct);
        var ids = invoices.Select(i => i.Id).ToArray();
        var apps = await s.Payables.Applications.Where(a => ids.Contains(a.InvoiceId)).ToListAsync(ct);
        var paymentIds = apps.Select(a => a.PaymentId).Distinct().ToArray();
        foreach (var paymentId in paymentIds) await Require("ReadVendorPayment",paymentId,ct);
        var payments = await s.Payables.Payments.Where(p => paymentIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id,ct);
        var lines = order.Lines.OrderBy(l => l.LineNumber).Select(l => new PurchaseLineProgress(l.Id,l.Quantity,
            receipts.SelectMany(r => r.Lines).Where(r => r.PurchaseOrderLineId == l.Id).Sum(r => r.Quantity),
            invoices.Where(i => i.Status == DocumentStatus.Draft).SelectMany(i => i.Lines).Where(il => il.PurchaseOrderLineId == l.Id).Sum(il => il.Quantity),
            invoices.Where(i => i.Status == DocumentStatus.Posted).SelectMany(i => i.Lines).Where(il => il.PurchaseOrderLineId == l.Id).Sum(il => il.Quantity))).ToArray();
        var links = invoices.Select(i => new VendorInvoiceLink(i,apps.Where(a => a.InvoiceId == i.Id).Select(a =>
            new VendorApplicationLink(a.Id,a.PaymentId,payments[a.PaymentId].Number,payments[a.PaymentId].JournalEntryId,a.Amount,a.ApplicationDate)).ToArray())).ToArray();
        var receiving = lines.Length > 0 && lines.All(l => l.Ordered == l.Received) ? "FullyReceived" : lines.Any(l => l.Received > 0) ? "PartiallyReceived" : "NotReceived";
        var billing = lines.Length > 0 && lines.All(l => l.Ordered == l.Invoiced) ? "FullyInvoiced" : lines.Any(l => l.Invoiced > 0) ? "PartiallyInvoiced" : "NotInvoiced";
        var posted = links.Where(l => l.Invoice.Status == DocumentStatus.Posted).ToArray();
        var settlement = posted.Length == 0 ? "NotBilled" : posted.All(l => l.Remaining == 0) ? "Settled" : posted.Any(l => l.Applied > 0) ? "PartiallySettled" : "Unsettled";
        return new PurchaseFlow(order.Id,order.Number,order.Status,receiving,billing,settlement,lines,receipts,links);
    },ct);
}
