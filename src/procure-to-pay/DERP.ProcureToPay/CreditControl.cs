using System.Text.Json;
using DERP.Abstractions;
using DERP.PaymentTerms;
using DERP.Payables;
using DERP.Purchasing;
using Microsoft.EntityFrameworkCore;

namespace DERP.ProcureToPay;

public sealed partial class PurchasingAccounting
{
    public Task<VendorFinancialSettings?> GetVendorFinancialSettings(Guid partyId, CancellationToken ct = default) => Run(async s =>
    {
        await Require("ReadVendorFinancialSettings", partyId, ct);
        return await s.Payables.FinancialSettings.AsNoTracking().SingleOrDefaultAsync(p => p.Id == partyId, ct);
    }, ct);

    public Task<VendorFinancialSettings> SetVendorFinancialSettings(Guid partyId, string termCode, decimal creditLimit,
        Guid? expectedVersion = null, CancellationToken ct = default) => Run(async s =>
    {
        await Require("SetVendorFinancialSettings", partyId, ct);
        if (!await s.Vendors.Vendors.AnyAsync(p => p.Id == partyId, ct)) throw new ArgumentException("Counterparty not found.");
        var code = PaymentTerm.NormalizeCode(termCode);
        var term = await s.Payables.Set<PaymentTerm>().SingleAsync(t => t.Code == code, ct);
        var settings = await s.Payables.FinancialSettings.SingleOrDefaultAsync(p => p.Id == partyId, ct);
        if (settings?.Version != expectedVersion) throw new DbUpdateConcurrencyException("Financial settings changed; reload before editing.");
        if (settings is null) s.Payables.Add(settings = new VendorFinancialSettings(partyId, term.Id, creditLimit));
        else settings.Change(term.Id, creditLimit);
        await s.Payables.SaveChangesAsync(ct);
        return settings;
    }, ct);

    private async Task FenceCredit(PurchasingSession s, Guid partyId, CancellationToken ct)
    {
        // A real write fence makes SERIALIZABLE waiters retry with a fresh snapshot.
        // The same row also serializes READ COMMITTED fulfillment and payment assignments.
        var settings = await s.Payables.FinancialSettings.SingleOrDefaultAsync(p => p.Id == partyId, ct);
        if (settings is null)
        {
            s.Payables.Add(new VendorFinancialSettings(partyId, PaymentTerm.PrepayId, 0));
            await s.Payables.SaveChangesAsync(ct);
        }
        await s.Payables.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE payables.financial_settings SET version = gen_random_uuid(), modified_at = {timeProvider.GetUtcNow()}, modified_by = {Actor()} WHERE id = {partyId}", ct);
    }

    private static async Task<TermSnapshot> DefaultTerms(PurchasingSession s, Guid partyId, CancellationToken ct)
    {
        var termId = await s.Payables.FinancialSettings.Where(p => p.Id == partyId).Select(p => (Guid?)p.DefaultTermId).SingleOrDefaultAsync(ct)
            ?? PaymentTerm.PrepayId;
        return (await s.Payables.Set<PaymentTerm>().AsNoTracking().SingleAsync(t => t.Id == termId, ct)).Snapshot();
    }

    private static async Task<TermSnapshot> TermsForOrder(PurchasingSession s, PurchaseOrder order, CancellationToken ct)
    {
        var captured = await s.Payables.OrderTerms.AsNoTracking().SingleOrDefaultAsync(t => t.Id == order.Id, ct);
        if (captured is not null) return captured.Snapshot();
        // Missing historical terms are not silently replaced by today's counterparty
        // agreement. Legacy accepted documents use a conservative PREPAY release policy.
        return order.Status is PurchaseOrderStatus.Draft or PurchaseOrderStatus.Rejected
            ? await DefaultTerms(s, order.VendorId, ct) : PaymentTerm.Prepay;
    }

    private static async Task CaptureTerms(PurchasingSession s, PurchaseOrder order, CancellationToken ct)
    {
        if (!await s.Payables.OrderTerms.AnyAsync(t => t.Id == order.Id, ct))
        {
            s.Payables.Add(new DERP.Payables.OrderFinancialTerms(order.Id, await DefaultTerms(s, order.VendorId, ct)));
            await s.Payables.SaveChangesAsync(ct);
        }
    }

    private async Task<CreditCheck> Credit(PurchasingSession s, PurchaseOrder order, CancellationToken ct, DateOnly? releaseDate = null)
    {
        var terms = await TermsForOrder(s, order, ct);
        var settings = await s.Payables.FinancialSettings.AsNoTracking().SingleOrDefaultAsync(p => p.Id == order.VendorId, ct);
        var asOf = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
        if (releaseDate is { } d && d < asOf) asOf = d;
        // Each amount belongs to one order. Invoice posting only moves value between
        // invoiced and uninvoiced categories; it never creates a second commitment.
        var invoices = await s.Payables.Invoices.AsNoTracking()
            .Where(i => i.VendorId == order.VendorId && i.Status == DocumentStatus.Posted)
            .Select(i => new { i.Id, OrderId = i.PurchaseOrderId, i.Total }).ToListAsync(ct);
        var applications = await s.Payables.Applications.AsNoTracking()
            .Where(a => s.Payables.Invoices.Any(i => i.Id == a.InvoiceId && i.VendorId == order.VendorId)
                && a.ApplicationDate <= asOf)
            .Select(a => new { a.InvoiceId, a.PaymentId, a.Amount }).ToListAsync(ct);
        var funding = await (from f in s.Payables.OrderFunding.AsNoTracking()
            join p in s.Payables.Payments.AsNoTracking() on f.PaymentId equals p.Id
            where p.VendorId == order.VendorId && p.Status == DocumentStatus.Posted && p.AccountingDate <= asOf
            select new { f.OrderId, f.PaymentId, p.Amount }).ToListAsync(ct);
        var orders = await s.Purchasing.PurchaseOrders.AsNoTracking().Include(o => o.Lines)
            .Where(o => o.VendorId == order.VendorId
                && (o.Status == PurchaseOrderStatus.Accepted || o.Status == PurchaseOrderStatus.Closed || o.Id == order.Id))
            .ToListAsync(ct);
        decimal Total(PurchaseOrder o) => o.Lines.Sum(l => decimal.Round(l.Quantity * l.UnitCost, 2, MidpointRounding.AwayFromZero));
        decimal Funded(Guid? id)
        {
            var assigned = funding.Where(f => f.OrderId == id).ToArray();
            var invoiceIds = invoices.Where(i => i.OrderId == id).Select(i => i.Id).ToHashSet();
            var assignedIds = assigned.Select(f => f.PaymentId).ToHashSet();
            return assigned.Sum(f => f.Amount) + applications.Where(a => invoiceIds.Contains(a.InvoiceId) && !assignedIds.Contains(a.PaymentId)).Sum(a => a.Amount);
        }
        var snapshots = await s.Payables.OrderTerms.AsNoTracking().Where(t => orders.Select(o => o.Id).Contains(t.Id)).ToListAsync(ct);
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
        exposure += invoices.Where(i => i.OrderId is null || !orderIds.Contains(i.OrderId.Value)).GroupBy(i => i.OrderId)
            .Sum(g => Math.Max(0, g.Sum(i => i.Total) - Funded(g.Key)));
        return new(terms.Code, settings?.CreditLimit ?? 0, exposure, Total(order), Funded(order.Id), terms.Kind == PaymentTermKind.Prepay)
        { TermId = terms.Id, PolicyVersion = settings?.Version, AsOf = asOf };
    }

    public Task<CreditCheck> CheckOrderCredit(Guid orderId, CancellationToken ct = default) => Run(async s =>
    {
        await Require("ReadPurchaseOrder", orderId, ct);
        var order = await InspectOrder(s, orderId, ct);
        await Require("ReadVendorFinancialSettings", order.VendorId, ct);
        return await Credit(s, order, ct);
    }, ct);

    public Task<PurchaseOperation> AssignOrderPayment(Guid commandId, Guid orderId, Guid paymentId, string method,
        CancellationToken ct = default) => Run(async s =>
    {
        const string verb = "AssignOrderPayment";
        await Require(verb, orderId, ct);
        await Require(verb, paymentId, ct);
        var request = JsonSerializer.Serialize(new { paymentId, method });
        if (await PreviousPurchase(s, commandId, orderId, verb, request, ct) is { } prior) return prior;
        var order = await Order(s, orderId, ct);
        await FenceCredit(s, order.VendorId, ct);
        var payment = await s.Payables.Payments.SingleAsync(p => p.Id == paymentId, ct);
        var available = !await s.Payables.OrderFunding.AnyAsync(f => f.PaymentId == payment.Id, ct)
            && !await s.Payables.Applications.AnyAsync(a => a.PaymentId == payment.Id
                && s.Payables.Invoices.Any(i => i.Id == a.InvoiceId && i.PurchaseOrderId != orderId), ct);
        var evaluation = Ready(Evaluate(verb, ("state", order.Status is PurchaseOrderStatus.Draft or PurchaseOrderStatus.Accepted or PurchaseOrderStatus.PendingApproval),
            ("payment", payment.Status == DocumentStatus.Posted && payment.VendorId == order.VendorId),
            ("available", available), ("values", !string.IsNullOrWhiteSpace(method) && method.Length <= 50)));
        s.Payables.Add(new OrderFunding(commandId, orderId, payment.Id, method));
        await s.Payables.SaveChangesAsync(ct);
        return await RecordPurchase(s, commandId, order, verb, request, order.Status, evaluation, new { payment.Id, payment.Amount, method }, ct);
    }, ct);
}
