using System.Text.Json;
using DERP.Abstractions;
using DERP.PaymentTerms;
using DERP.Receivables;
using DERP.Sales;
using Microsoft.EntityFrameworkCore;

namespace DERP.OrderToCash;

public sealed partial class SalesAccounting
{
    public Task<CustomerFinancialSettings?> GetCustomerFinancialSettings(Guid partyId, CancellationToken ct = default) => Run(async s =>
    {
        await RequirePermission("ReadCustomerFinancialSettings", partyId, ct);
        return await s.Receivables.FinancialSettings.AsNoTracking().SingleOrDefaultAsync(p => p.Id == partyId, ct);
    }, ct);

    public Task<CustomerFinancialSettings> SetCustomerFinancialSettings(Guid partyId, string termCode, decimal creditLimit,
        Guid? expectedVersion = null, CancellationToken ct = default) => Run(async s =>
    {
        await RequirePermission("SetCustomerFinancialSettings", partyId, ct);
        if (!await s.Customers.Customers.AnyAsync(p => p.Id == partyId, ct)) throw new ArgumentException("Counterparty not found.");
        var code = PaymentTerm.NormalizeCode(termCode);
        var term = await s.Receivables.Set<PaymentTerm>().SingleAsync(t => t.Code == code, ct);
        var settings = await s.Receivables.FinancialSettings.SingleOrDefaultAsync(p => p.Id == partyId, ct);
        if (settings?.Version != expectedVersion) throw new DbUpdateConcurrencyException("Financial settings changed; reload before editing.");
        if (settings is null) s.Receivables.Add(settings = new CustomerFinancialSettings(partyId, term.Id, creditLimit));
        else settings.Change(term.Id, creditLimit);
        await s.Receivables.SaveChangesAsync(ct);
        return settings;
    }, ct);

    private async Task FenceCredit(AccountingSession s, Guid partyId, CancellationToken ct)
    {
        // A real write fence makes SERIALIZABLE waiters retry with a fresh snapshot.
        // The same row also serializes READ COMMITTED fulfillment and payment assignments.
        var settings = await s.Receivables.FinancialSettings.SingleOrDefaultAsync(p => p.Id == partyId, ct);
        if (settings is null)
        {
            s.Receivables.Add(new CustomerFinancialSettings(partyId, PaymentTerm.PrepayId, 0));
            await s.Receivables.SaveChangesAsync(ct);
        }
        await s.Receivables.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE receivables.financial_settings SET version = gen_random_uuid(), modified_at = {timeProvider.GetUtcNow()}, modified_by = {Actor()} WHERE id = {partyId}", ct);
    }

    private static async Task<TermSnapshot> DefaultTerms(AccountingSession s, Guid partyId, CancellationToken ct)
    {
        var termId = await s.Receivables.FinancialSettings.Where(p => p.Id == partyId).Select(p => (Guid?)p.DefaultTermId).SingleOrDefaultAsync(ct)
            ?? PaymentTerm.PrepayId;
        return (await s.Receivables.Set<PaymentTerm>().AsNoTracking().SingleAsync(t => t.Id == termId, ct)).Snapshot();
    }

    private static async Task<TermSnapshot> TermsForOrder(AccountingSession s, SalesOrder order, CancellationToken ct)
    {
        var captured = await s.Receivables.OrderTerms.AsNoTracking().SingleOrDefaultAsync(t => t.Id == order.Id, ct);
        if (captured is not null) return captured.Snapshot();
        // Missing historical terms are not silently replaced by today's counterparty
        // agreement. Legacy accepted documents use a conservative PREPAY release policy.
        return order.Status is OrderStatus.Draft or OrderStatus.Rejected
            ? await DefaultTerms(s, order.CustomerId, ct) : PaymentTerm.Prepay;
    }

    private static async Task CaptureTerms(AccountingSession s, SalesOrder order, CancellationToken ct)
    {
        if (!await s.Receivables.OrderTerms.AnyAsync(t => t.Id == order.Id, ct))
        {
            s.Receivables.Add(new DERP.Receivables.OrderFinancialTerms(order.Id, await DefaultTerms(s, order.CustomerId, ct)));
            await s.Receivables.SaveChangesAsync(ct);
        }
    }

    private async Task<CreditCheck> Credit(AccountingSession s, SalesOrder order, CancellationToken ct, DateOnly? releaseDate = null)
    {
        var terms = await TermsForOrder(s, order, ct);
        var settings = await s.Receivables.FinancialSettings.AsNoTracking().SingleOrDefaultAsync(p => p.Id == order.CustomerId, ct);
        var asOf = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
        if (releaseDate is { } d && d < asOf) asOf = d;
        // Each amount belongs to one order. Invoice posting only moves value between
        // invoiced and uninvoiced categories; it never creates a second commitment.
        var invoices = await s.Receivables.Invoices.AsNoTracking()
            .Where(i => i.CustomerId == order.CustomerId && i.Status == DocumentStatus.Posted)
            .Select(i => new { i.Id, OrderId = i.SalesOrderId, i.Total }).ToListAsync(ct);
        var applications = await s.Receivables.Applications.AsNoTracking()
            .Where(a => s.Receivables.Invoices.Any(i => i.Id == a.InvoiceId && i.CustomerId == order.CustomerId)
                && a.ApplicationDate <= asOf)
            .Select(a => new { a.InvoiceId, a.ReceiptId, a.Amount }).ToListAsync(ct);
        var funding = await (from f in s.Receivables.OrderFunding.AsNoTracking()
            join p in s.Receivables.Receipts.AsNoTracking() on f.ReceiptId equals p.Id
            where p.CustomerId == order.CustomerId && p.Status == DocumentStatus.Posted && p.AccountingDate <= asOf
            select new { f.OrderId, f.ReceiptId, p.Amount }).ToListAsync(ct);
        var orders = await s.Sales.SalesOrders.AsNoTracking().Include(o => o.Lines)
            .Where(o => o.CustomerId == order.CustomerId
                && (o.Status == OrderStatus.Accepted || o.Status == OrderStatus.Closed || o.Id == order.Id))
            .ToListAsync(ct);
        decimal Total(SalesOrder o) => o.Total;
        decimal Funded(Guid id)
        {
            var assigned = funding.Where(f => f.OrderId == id).ToArray();
            var invoiceIds = invoices.Where(i => i.OrderId == id).Select(i => i.Id).ToHashSet();
            var assignedIds = assigned.Select(f => f.ReceiptId).ToHashSet();
            return assigned.Sum(f => f.Amount) + applications.Where(a => invoiceIds.Contains(a.InvoiceId) && !assignedIds.Contains(a.ReceiptId)).Sum(a => a.Amount);
        }
        var snapshots = await s.Receivables.OrderTerms.AsNoTracking().Where(t => orders.Select(o => o.Id).Contains(t.Id)).ToListAsync(ct);
        var snapshotsById = snapshots.ToDictionary(t => t.Id, t => t.Snapshot());
        var exposure = orders.Sum(o =>
        {
            var billed = invoices.Where(i => i.OrderId == o.Id).Sum(i => i.Total);
            var snapshot = snapshotsById.GetValueOrDefault(o.Id) ?? (o.Id == order.Id ? terms : PaymentTerm.Prepay);
            var obligation = snapshot.Kind == PaymentTermKind.Prepay ? billed : Math.Max(Total(o), billed);
            return Math.Max(0, obligation - Funded(o.Id));
        });
        // Retained invoice debt counts even if its source order is no longer an open commitment.
        var orderIds = orders.Select(o => o.Id).ToHashSet();
        exposure += invoices.Where(i => !orderIds.Contains(i.OrderId)).GroupBy(i => i.OrderId)
            .Sum(g => Math.Max(0, g.Sum(i => i.Total) - Funded(g.Key)));
        return new(terms.Code, settings?.CreditLimit ?? 0, exposure, Total(order), Funded(order.Id), terms.Kind == PaymentTermKind.Prepay)
        { TermId = terms.Id, PolicyVersion = settings?.Version, AsOf = asOf };
    }

    public Task<CreditCheck> CheckOrderCredit(Guid orderId, CancellationToken ct = default) => Run(async s =>
    {
        await RequirePermission("ReadOrder", orderId, ct);
        var order = await s.Sales.SalesOrders.Include(o => o.Lines).SingleAsync(o => o.Id == orderId, ct);
        await RequirePermission("ReadCustomerFinancialSettings", order.CustomerId, ct);
        return await Credit(s, order, ct);
    }, ct);

    public Task<OrderOperation> AssignOrderPayment(Guid commandId, Guid orderId, Guid receiptId, string method,
        CancellationToken ct = default) => Run(async s =>
    {
        const string verb = "AssignOrderPayment";
        await RequirePermission(verb, orderId, ct);
        await RequirePermission(verb, receiptId, ct);
        var request = JsonSerializer.Serialize(new { receiptId, method });
        if (await Previous(s, commandId, orderId, verb, request, ct) is { } prior) return prior;
        var order = await s.Sales.SalesOrders.FromSqlInterpolated($"SELECT * FROM sales.sales_orders WHERE id = {orderId} FOR UPDATE")
            .Include(o => o.Lines).SingleAsync(ct);
        await FenceCredit(s, order.CustomerId, ct);
        var payment = await s.Receivables.Receipts.SingleAsync(p => p.Id == receiptId, ct);
        var available = !await s.Receivables.OrderFunding.AnyAsync(f => f.ReceiptId == payment.Id, ct)
            && !await s.Receivables.Applications.AnyAsync(a => a.ReceiptId == payment.Id
                && s.Receivables.Invoices.Any(i => i.Id == a.InvoiceId && i.SalesOrderId != orderId), ct);
        var evaluation = Decide(verb, ("state", order.Status is OrderStatus.Draft or OrderStatus.Accepted or OrderStatus.PendingApproval),
            ("payment", payment.Status == DocumentStatus.Posted && payment.CustomerId == order.CustomerId),
            ("available", available), ("values", !string.IsNullOrWhiteSpace(method) && method.Length <= 50));
        s.Receivables.Add(new OrderFunding(commandId, orderId, payment.Id, method));
        await s.Receivables.SaveChangesAsync(ct);
        return await Record(s, commandId, orderId, verb, request, order.Status, order.Status, evaluation, ct);
    }, ct);
}
