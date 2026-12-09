using DERP.Abstractions;
using DERP.Payables;
using Microsoft.EntityFrameworkCore;

namespace DERP.ProcureToPay;

public sealed partial class PurchasingAccounting
{
    public Task<Payment> RecordVendorPayment(Guid paymentId, Guid vendorId, DateOnly paymentDate, decimal amount, string reference, CancellationToken ct = default) =>
        RecordVendorPayment(paymentId, vendorId, paymentDate, amount, reference, null, ct);

    public Task<Payment> RecordVendorPayment(Guid paymentId, Guid vendorId, DateOnly paymentDate, decimal amount,
        string reference, Guid? sourceOrderId, CancellationToken ct = default) => Run(async s =>
    {
        const string verb = "RecordVendorPayment";
        await Require(verb,vendorId,ct);
        if (sourceOrderId is { } orderId)
        {
            await Require("ReadPurchaseOrder", orderId, ct);
            var origin = await s.Purchasing.PurchaseOrders.AsNoTracking().SingleOrDefaultAsync(o => o.Id == orderId, ct);
            if (origin is null || origin.VendorId != vendorId) throw new ArgumentException("Source order must belong to this vendor.");
        }
        // Preserve the legacy request fingerprint for callers without an origin.
        var request = sourceOrderId is null ? Request(new { vendorId,paymentDate,Amount = Decimal(amount),reference })
            : Request(new { vendorId,paymentDate,Amount = Decimal(amount),reference,sourceOrderId });
        if (await PreviousPayables(s,paymentId,paymentId,verb,request,ct) is not null)
        {
            await Require("ReadVendorPayment",paymentId,ct);
            return await s.Payables.Payments.SingleAsync(p => p.Id == paymentId,ct);
        }
        var evaluation = Ready(Evaluate(verb,("vendor",await s.Vendors.Vendors.AnyAsync(v => v.Id == vendorId,ct)),
            ("values", paymentDate != default && MoneyValid(amount) && !string.IsNullOrWhiteSpace(reference) && reference.Length <= 200)));
        var payment = new Payment(paymentId,vendorId,paymentDate,amount,reference,sourceOrderId);
        s.Payables.Add(payment); await s.Payables.SaveChangesAsync(ct);
        await RecordPayables(s,paymentId,paymentId,verb,request,evaluation,PaymentEvidence(payment),ct);
        return payment;
    },ct);
    private static object PaymentEvidence(Payment payment) => new { payment.Id,payment.Number,payment.VendorId,payment.PaymentDate,
        payment.Amount,payment.Reference,payment.SourceOrderId,payment.Status,payment.JournalEntryId,payment.AccountingDate };
    private async Task<DecisionEvaluation> EvaluatePayment(PurchasingSession s, Payment payment, DateOnly date, CancellationToken ct, bool inspection = false) =>
        Evaluate("PostVendorPayment",("state",payment.Status == DocumentStatus.Draft),("date",date != default && date >= payment.PaymentDate),("accounts",await PaymentAccountsValid(s,ct,inspection)));
    public Task<Guid> PostVendorPayment(Guid commandId, Guid paymentId, DateOnly accountingDate, CancellationToken ct = default, Guid? expectedVersion = null) => Run(async s =>
    {
        const string verb = "PostVendorPayment";
        await Require(verb,paymentId,ct);
        var request = expectedVersion is null ? Request(new { accountingDate }) : Request(new { accountingDate, expectedVersion });
        var previous = await PreviousPayables(s,commandId,paymentId,verb,request,ct);
        var payment = await s.Payables.Payments.SingleOrDefaultAsync(p => p.Id == paymentId,ct)
            ?? throw new KeyNotFoundException("Vendor payment was not found.");
        if (previous is not null) return payment.JournalEntryId!.Value;
        if (expectedVersion is { } version && (version == Guid.Empty || payment.Version != version))
            throw new DbUpdateConcurrencyException("Vendor payment changed; reload before posting.");
        var evaluation = Ready(await EvaluatePayment(s,payment,accountingDate,ct));
        var j = await Journal(s,"payables.payments",paymentId,accountingDate,$"Vendor payment {payment.Number}",payment.Amount,accounts.Payables,accounts.Cash,ct, occurrenceDate: payment.PaymentDate);
        payment.Post(j.Id,accountingDate,timeProvider.GetUtcNow(),Actor()); await s.Payables.SaveChangesAsync(ct);
        await RecordPayables(s,commandId,paymentId,verb,request,evaluation,PaymentEvidence(payment),ct);
        return j.Id;
    },ct);
    private async Task<DecisionEvaluation> EvaluateApplication(PurchasingSession s, Invoice invoice, Payment payment,
        decimal amount, DateOnly date, CancellationToken ct)
    {
        var invoiceUsed = await s.Payables.Applications.Where(a => a.InvoiceId == invoice.Id).SumAsync(a => a.Amount,ct);
        var paymentUsed = await s.Payables.Applications.Where(a => a.PaymentId == payment.Id).SumAsync(a => a.Amount,ct);
        var funding = await s.Payables.OrderFunding.AsNoTracking().SingleOrDefaultAsync(f => f.PaymentId == payment.Id, ct);
        return Evaluate("ApplyVendorPayment", ("funding", funding is null || funding.OrderId == invoice.PurchaseOrderId), ("documents",invoice.Status == DocumentStatus.Posted && payment.Status == DocumentStatus.Posted),
            ("vendor",invoice.VendorId == payment.VendorId),("date",date != default && date >= invoice.AccountingDate && date >= payment.AccountingDate),
            ("amount",MoneyValid(amount) && amount <= invoice.Total - invoiceUsed && amount <= payment.Amount - paymentUsed));
    }
    public Task<PaymentApplication> ApplyVendorPayment(Guid applicationId, Guid invoiceId, Guid paymentId, decimal amount,
        DateOnly applicationDate, CancellationToken ct = default, Guid? invoiceVersion = null, Guid? paymentVersion = null) => Run(async s =>
    {
        const string verb = "ApplyVendorPayment";
        await Require(verb,invoiceId,ct); await Require(verb,paymentId,ct);
        var request = invoiceVersion is null && paymentVersion is null
            ? Request(new { invoiceId,paymentId,Amount = Decimal(amount),applicationDate })
            : Request(new { invoiceId,paymentId,Amount = Decimal(amount),applicationDate,invoiceVersion,paymentVersion });
        if (await PreviousPayables(s,applicationId,invoiceId,verb,request,ct) is not null)
            return await s.Payables.Applications.SingleAsync(a => a.Id == applicationId,ct);
        var invoice = await s.Payables.Invoices.SingleOrDefaultAsync(i => i.Id == invoiceId,ct)
            ?? throw new KeyNotFoundException("Vendor invoice was not found.");
        var order = invoice.PurchaseOrderId is { } orderId ? await Order(s,orderId,ct) : null;
        await FenceCredit(s, invoice.VendorId, ct);
        var payment = await s.Payables.Payments.SingleOrDefaultAsync(p => p.Id == paymentId,ct)
            ?? throw new KeyNotFoundException("Vendor payment was not found.");
        if (invoiceVersion is { } iv && (iv == Guid.Empty || iv != invoice.Version)
            || paymentVersion is { } pv && (pv == Guid.Empty || pv != payment.Version))
            throw new DbUpdateConcurrencyException("Settlement documents changed; reload before applying.");
        var evaluation = Ready(await EvaluateApplication(s,invoice,payment,amount,applicationDate,ct));
        var app = new PaymentApplication(applicationId,invoiceId,paymentId,amount,applicationDate);
        s.Payables.Add(app); await s.Payables.SaveChangesAsync(ct);
        await RecordPayables(s,applicationId,invoiceId,verb,request,evaluation,new { app.Id,app.InvoiceId,app.PaymentId,app.Amount,app.ApplicationDate },ct);
        if (order is not null)
            await RecordPurchase(s,applicationId,order,verb,request,order.Status,evaluation,new { app.Id,app.InvoiceId,app.PaymentId,app.Amount },ct);
        return app;
    },ct);
    public Task<OperationPreview> ExplainPayment(Guid paymentId, DateOnly accountingDate, CancellationToken ct = default) => Run(async s =>
    {
        const string verb = "PostVendorPayment";
        var denied = await PreviewPermission("ReadVendorPayment", verb, paymentId, ct);
        var payment = await s.Payables.Payments.AsNoTracking().SingleOrDefaultAsync(p => p.Id == paymentId,ct)
            ?? throw new KeyNotFoundException("Vendor payment was not found.");
        return Preview(paymentId, payment.Version, verb, denied ?? await EvaluatePayment(s,payment,accountingDate,ct,inspection: true));
    },ct);
    public Task<OperationPreview> ExplainApplication(Guid invoiceId, Guid paymentId, decimal amount, DateOnly applicationDate, CancellationToken ct = default) => Run(async s =>
    {
        const string verb = "ApplyVendorPayment";
        var invoiceDenied = await PreviewPermission("ReadVendorInvoice", verb, invoiceId, ct);
        var paymentDenied = await PreviewPermission("ReadVendorPayment", verb, paymentId, ct);
        var invoice = await s.Payables.Invoices.AsNoTracking().SingleOrDefaultAsync(i => i.Id == invoiceId,ct)
            ?? throw new KeyNotFoundException("Vendor invoice was not found.");
        var payment = await s.Payables.Payments.AsNoTracking().SingleOrDefaultAsync(p => p.Id == paymentId,ct)
            ?? throw new KeyNotFoundException("Vendor payment was not found.");
        return Preview(invoiceId, invoice.Version, verb, invoiceDenied ?? paymentDenied ??
            await EvaluateApplication(s,invoice,payment,amount,applicationDate,ct))
            with { RelatedVersions = new Dictionary<Guid, Guid> { [paymentId] = payment.Version } };
    },ct);
}
