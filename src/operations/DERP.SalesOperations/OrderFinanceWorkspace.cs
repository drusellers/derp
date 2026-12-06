using DERP.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace DERP.OrderToCash;

public sealed partial class SalesAccounting
{
    /// <summary>Bounded read-only finance facts, with independent resource authorization. Origin is not assignment.</summary>
    public Task<OrderFinanceSnapshot> OrderFinance(Guid orderId, CancellationToken ct = default) => Run(async s =>
    {
        await RequirePermission("ReadOrder", orderId, ct);
        var order = await s.Sales.SalesOrders.AsNoTracking().SingleAsync(o => o.Id == orderId, ct);
        var invoices = await s.Receivables.Invoices.AsNoTracking().Include(i => i.Lines)
            .Where(i => i.SalesOrderId == orderId).OrderBy(i => i.Number).Take(101).ToListAsync(ct);
        foreach (var invoice in invoices) await RequirePermission("ReadInvoice", invoice.Id, ct);
        var invoiceIds = invoices.Select(i => i.Id).ToArray();
        var applied = await s.Receivables.Applications.AsNoTracking().Where(a => invoiceIds.Contains(a.InvoiceId))
            .GroupBy(a => a.InvoiceId).Select(g => new { Id = g.Key, Amount = g.Sum(a => a.Amount) }).ToDictionaryAsync(a => a.Id, a => a.Amount, ct);
        var funds = await s.Receivables.Receipts.AsNoTracking()
            .Where(p => p.CustomerId == order.CustomerId &&
                (p.SourceOrderId == orderId || s.Receivables.Applications.Any(a => a.ReceiptId == p.Id && s.Receivables.Invoices.Any(i => i.Id == a.InvoiceId && i.SalesOrderId == orderId))
                    || s.Receivables.OrderFunding.Any(f => f.OrderId == orderId && f.ReceiptId == p.Id)
                    || (p.Status == DERP.Receivables.DocumentStatus.Posted
                        && !s.Receivables.OrderFunding.Any(f => f.ReceiptId == p.Id && f.OrderId != orderId)
                        && (s.Receivables.Applications.Where(a => a.ReceiptId == p.Id).Sum(a => (decimal?)a.Amount) ?? 0) < p.Amount)))
            .OrderByDescending(p => p.SourceOrderId == orderId).ThenBy(p => p.Number).Take(101).ToListAsync(ct);
        foreach (var fund in funds) await RequirePermission("ReadReceipt", fund.Id, ct);
        var fundIds = funds.Select(p => p.Id).ToArray();
        var funding = await s.Receivables.OrderFunding.AsNoTracking().Where(f => fundIds.Contains(f.ReceiptId))
            .ToDictionaryAsync(f => f.ReceiptId, f => f.OrderId, ct);
        var used = await s.Receivables.Applications.AsNoTracking().Where(a => fundIds.Contains(a.ReceiptId))
            .GroupBy(a => a.ReceiptId).Select(g => new { Id = g.Key, Amount = g.Sum(a => a.Amount) }).ToDictionaryAsync(a => a.Id, a => a.Amount, ct);
        var usedElsewhere = await (from a in s.Receivables.Applications.AsNoTracking()
            join i in s.Receivables.Invoices.AsNoTracking() on a.InvoiceId equals i.Id
            where fundIds.Contains(a.ReceiptId) && i.SalesOrderId != orderId
            select a.ReceiptId).Distinct().ToListAsync(ct);
        var usedHere = await (from a in s.Receivables.Applications.AsNoTracking()
            join i in s.Receivables.Invoices.AsNoTracking() on a.InvoiceId equals i.Id
            where fundIds.Contains(a.ReceiptId) && i.SalesOrderId == orderId
            select a.ReceiptId).Distinct().ToListAsync(ct);
        return new OrderFinanceSnapshot(funds.Take(100).Select(p =>
        {
            Guid? assigned = funding.TryGetValue(p.Id, out var target) ? target : null;
            var remaining = p.Amount - used.GetValueOrDefault(p.Id);
            var posted = p.Status == DERP.Receivables.DocumentStatus.Posted;
            return new OrderCashRow(p.Id, p.Number, p.Status.ToString(), p.ReceiptDate, p.Amount, remaining,
                p.SourceOrderId, assigned, posted && assigned is null && !usedElsewhere.Contains(p.Id),
                posted && remaining > 0 && (assigned is null || assigned == orderId), p.JournalEntryId, usedHere.Contains(p.Id));
        }).ToArray(), invoices.Take(100).Select(i => new OrderInvoiceRow(i.Id, i.Number, i.Status.ToString(),
            i.InvoiceDate, i.DueDate, i.Total, i.Total - applied.GetValueOrDefault(i.Id),
            i.ShippingAmount, i.TaxAmount, i.JournalEntryId,
            i.Lines.OrderBy(l => l.LineNumber).Select(l => new OrderInvoiceLine(l.LineNumber, l.Description,
                l.Quantity, l.UnitPrice, l.Amount)).ToArray())).ToArray(), funds.Count > 100, invoices.Count > 100);
    }, ct);
}
