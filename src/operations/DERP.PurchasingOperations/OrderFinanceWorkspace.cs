using DERP.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace DERP.ProcureToPay;

public sealed partial class PurchasingAccounting
{
    /// <summary>Bounded read-only finance facts, with independent resource authorization. Origin is not assignment.</summary>
    public Task<OrderFinanceSnapshot> OrderFinance(Guid orderId, CancellationToken ct = default) => Run(async s =>
    {
        await Require("ReadPurchaseOrder", orderId, ct);
        var order = await s.Purchasing.PurchaseOrders.AsNoTracking().SingleAsync(o => o.Id == orderId, ct);
        var invoices = await s.Payables.Invoices.AsNoTracking().Include(i => i.Lines)
            .Where(i => i.PurchaseOrderId == orderId).OrderBy(i => i.Number).Take(101).ToListAsync(ct);
        foreach (var invoice in invoices) await Require("ReadVendorInvoice", invoice.Id, ct);
        var invoiceIds = invoices.Select(i => i.Id).ToArray();
        var applied = await s.Payables.Applications.AsNoTracking().Where(a => invoiceIds.Contains(a.InvoiceId))
            .GroupBy(a => a.InvoiceId).Select(g => new { Id = g.Key, Amount = g.Sum(a => a.Amount) }).ToDictionaryAsync(a => a.Id, a => a.Amount, ct);
        var funds = await s.Payables.Payments.AsNoTracking()
            .Where(p => p.VendorId == order.VendorId &&
                (p.SourceOrderId == orderId || s.Payables.Applications.Any(a => a.PaymentId == p.Id && s.Payables.Invoices.Any(i => i.Id == a.InvoiceId && i.PurchaseOrderId == orderId))
                    || s.Payables.OrderFunding.Any(f => f.OrderId == orderId && f.PaymentId == p.Id)
                    || (p.Status == DERP.Payables.DocumentStatus.Posted
                        && !s.Payables.OrderFunding.Any(f => f.PaymentId == p.Id && f.OrderId != orderId)
                        && (s.Payables.Applications.Where(a => a.PaymentId == p.Id).Sum(a => (decimal?)a.Amount) ?? 0) < p.Amount)))
            .OrderByDescending(p => p.SourceOrderId == orderId).ThenBy(p => p.Number).Take(101).ToListAsync(ct);
        foreach (var fund in funds) await Require("ReadVendorPayment", fund.Id, ct);
        var fundIds = funds.Select(p => p.Id).ToArray();
        var funding = await s.Payables.OrderFunding.AsNoTracking().Where(f => fundIds.Contains(f.PaymentId))
            .ToDictionaryAsync(f => f.PaymentId, f => f.OrderId, ct);
        var used = await s.Payables.Applications.AsNoTracking().Where(a => fundIds.Contains(a.PaymentId))
            .GroupBy(a => a.PaymentId).Select(g => new { Id = g.Key, Amount = g.Sum(a => a.Amount) }).ToDictionaryAsync(a => a.Id, a => a.Amount, ct);
        var usedElsewhere = await (from a in s.Payables.Applications.AsNoTracking()
            join i in s.Payables.Invoices.AsNoTracking() on a.InvoiceId equals i.Id
            where fundIds.Contains(a.PaymentId) && i.PurchaseOrderId != orderId
            select a.PaymentId).Distinct().ToListAsync(ct);
        var usedHere = await (from a in s.Payables.Applications.AsNoTracking()
            join i in s.Payables.Invoices.AsNoTracking() on a.InvoiceId equals i.Id
            where fundIds.Contains(a.PaymentId) && i.PurchaseOrderId == orderId
            select a.PaymentId).Distinct().ToListAsync(ct);
        return new OrderFinanceSnapshot(funds.Take(100).Select(p =>
        {
            Guid? assigned = funding.TryGetValue(p.Id, out var target) ? target : null;
            var remaining = p.Amount - used.GetValueOrDefault(p.Id);
            var posted = p.Status == DERP.Payables.DocumentStatus.Posted;
            return new OrderCashRow(p.Id, p.Number, p.Status.ToString(), p.PaymentDate, p.Amount, remaining,
                p.SourceOrderId, assigned, posted && assigned is null && !usedElsewhere.Contains(p.Id),
                posted && remaining > 0 && (assigned is null || assigned == orderId), p.JournalEntryId, usedHere.Contains(p.Id));
        }).ToArray(), invoices.Take(100).Select(i => new OrderInvoiceRow(i.Id, i.Number, i.Status.ToString(),
            i.InvoiceDate, i.DueDate, i.Total, i.Total - applied.GetValueOrDefault(i.Id),
            i.FreightAmount, i.TaxAmount, i.JournalEntryId,
            i.Lines.OrderBy(l => l.LineNumber).Select(l => new OrderInvoiceLine(l.LineNumber, l.Description,
                l.Quantity, l.UnitCost, l.Amount)).ToArray())).ToArray(), funds.Count > 100, invoices.Count > 100);
    }, ct);
}
