using DERP.Abstractions;
using DERP.Payables;
using DERP.Purchasing;
using Microsoft.EntityFrameworkCore;

namespace DERP.ProcureToPay;

public sealed partial class PurchasingAccounting
{
    private static bool ChargeValid(decimal amount) => amount == 0 || MoneyValid(amount);

    private async Task<bool> ChargeAccountsValid(PurchasingSession s, Invoice invoice, CancellationToken ct, bool inspection)
    {
        var required = new List<Guid>();
        if (invoice.FreightAmount > 0) required.Add(accounts.FreightExpense);
        if (invoice.TaxAmount > 0) required.Add(accounts.PurchaseTaxExpense);
        if (required.Count == 0) return true;
        if (required.Contains(Guid.Empty) || required.Distinct().Count() != required.Count) return false;
        var ids = required.ToArray();
        var rows = inspection
            ? await s.Gl.Accounts.AsNoTracking().Where(a => ids.Contains(a.Id)).ToListAsync(ct)
            : await s.Gl.Accounts.FromSqlInterpolated($"SELECT * FROM gl.accounts WHERE id = ANY({ids}) ORDER BY id FOR SHARE").ToListAsync(ct);
        return rows.Count == ids.Length && rows.All(a => a.IsActive && a.Type == DERP.GL.AccountType.Expense);
    }

    private sealed record MatchedLine(PurchaseReceiptLine Receipt, decimal Quantity, decimal Amount);
    private sealed record MatchingFacts(DecisionEvaluation Evaluation, IReadOnlyList<MatchedLine> Lines);
    private async Task<MatchingFacts> EvaluateMatching(PurchasingSession s, PurchaseOrder order, DateOnly invoiceDate,
        DateOnly dueDate, string number, IReadOnlyDictionary<Guid,decimal>? selected, CancellationToken ct, bool inspection = false, decimal freightAmount = 0, decimal taxAmount = 0)
    {
        var receipts = await s.Purchasing.Receipts.Where(r => r.PurchaseOrderId == order.Id).Include(r => r.Lines).ToListAsync(ct);
        foreach (var receipt in receipts)
        {
            if (inspection && !await authorizer.IsAllowed("ReadPurchaseReceipt", receipt.Id, ct))
                return new(Denied("PrepareVendorInvoice"), []);
            if (!inspection) await Require("ReadPurchaseReceipt", receipt.Id, ct);
        }
        var receiptLines = receipts.SelectMany(r => r.Lines).ToArray();
        var used = await s.Payables.InvoiceLines.Where(l => s.Payables.Invoices.Any(i => i.Id == l.InvoiceId && i.PurchaseOrderId == order.Id && i.Status != DocumentStatus.Cancelled)).ToListAsync(ct);
        var remaining = receiptLines.ToDictionary(l => l.Id, l => l.Quantity - used.Where(u => u.PurchaseReceiptLineId == l.Id).Sum(u => u.Quantity));
        var requested = selected ?? remaining.Where(p => p.Value > 0).ToDictionary(p => p.Key,p => p.Value);
        var valid = requested.Count > 0 && requested.All(p => QuantityValid(p.Value) && remaining.TryGetValue(p.Key, out var q) && p.Value <= q);
        var matched = new List<MatchedLine>();
        var roundingSafe = true;
        if (valid)
            foreach (var entry in requested.OrderBy(p => p.Key))
            {
                var receipt = receiptLines.Single(l => l.Id == entry.Key);
                var value = receipt.Amount - used.Where(l => l.PurchaseReceiptLineId == receipt.Id).Sum(l => l.Amount);
                // Allocate retained receipt value; the final allocation takes the exact residual.
                var amount = entry.Value == remaining[entry.Key] ? value : decimal.Round(value / remaining[entry.Key] * entry.Value,2,MidpointRounding.AwayFromZero);
                // Every split of a valued receipt must carry and retain positive value.
                // Reject zero-valued partial reservations too: cancelling one after later
                // allocations post could otherwise restore quantity without restoring value.
                if (entry.Value < remaining[entry.Key] && receipt.Amount > 0 && (amount <= 0 || amount >= value))
                    roundingSafe = false;
                matched.Add(new(receipt, entry.Value, amount));
            }
        var evaluation = Evaluate("PrepareVendorInvoice", ("state", order.Status == PurchaseOrderStatus.Accepted),
            ("quantity", valid), ("date", invoiceDate != default && invoiceDate >= order.OrderDate && dueDate >= invoiceDate),
            ("number", !string.IsNullOrWhiteSpace(number) && number.Trim().Length <= 200
                && !await s.Payables.Invoices.AnyAsync(i => i.VendorId == order.VendorId && i.VendorInvoiceNumber == number.Trim() && i.Status != DocumentStatus.Cancelled, ct)),
            ("rounding", roundingSafe), ("charges", ChargeValid(freightAmount) && ChargeValid(taxAmount)),
            ("value", MoneyValid(matched.Sum(l => l.Amount)) && MoneyValid(matched.Sum(l => l.Amount) + freightAmount + taxAmount)));
        return new(evaluation, matched);
    }
    public Task<Invoice> PrepareVendorInvoice(Guid invoiceId, Guid orderId, string vendorInvoiceNumber, DateOnly invoiceDate,
        DateOnly? dueDate = null, IReadOnlyDictionary<Guid,decimal>? quantities = null, CancellationToken ct = default, string? paymentTermCode = null,
        decimal freightAmount = 0, decimal taxAmount = 0)
    {
        ArgumentNullException.ThrowIfNull(vendorInvoiceNumber);
        var selected = quantities?.ToDictionary(p => p.Key,p => p.Value);
        var number = vendorInvoiceNumber.Trim();
        return Run(async s =>
        {
            const string verb = "PrepareVendorInvoice";
            await Require(verb, orderId, ct);
            var selection = selected?.OrderBy(p => p.Key).Select(p => new { p.Key, Quantity = Decimal(p.Value) }).ToArray();
            var request = paymentTermCode is null ? Request(new { orderId, number, invoiceDate, dueDate, Quantities = selection })
                : Request(new { orderId, number, invoiceDate, dueDate, paymentTermCode, Quantities = selection });
            // Preserve legacy zero-charge canonical requests for retries.
            if (freightAmount != 0 || taxAmount != 0)
                request = Request(new { orderId, number, invoiceDate, dueDate, paymentTermCode, Quantities = selection,
                    FreightAmount = Decimal(freightAmount), TaxAmount = Decimal(taxAmount) });
            if (await PreviousPayables(s, invoiceId, invoiceId, verb, request, ct) is not null)
            {
                await Require("ReadVendorInvoice", invoiceId, ct);
                return await s.Payables.Invoices.Include(i => i.Lines).SingleAsync(i => i.Id == invoiceId, ct);
            }
            var order = await Order(s,orderId,ct);
            var terms = paymentTermCode is null ? await TermsForOrder(s, order, ct)
                : (await s.Payables.Set<DERP.PaymentTerms.PaymentTerm>().SingleAsync(t =>
                    t.Code == DERP.PaymentTerms.PaymentTerm.NormalizeCode(paymentTermCode), ct)).Snapshot();
            var resolvedDueDate = dueDate ?? terms.DueDate(invoiceDate);
            var facts = await EvaluateMatching(s,order,invoiceDate,resolvedDueDate,number,selected,ct, freightAmount: freightAmount, taxAmount: taxAmount);
            var evaluation = Ready(facts.Evaluation);
            var vendor = await s.Vendors.Vendors.SingleAsync(v => v.Id == order.VendorId,ct);
            var invoice = new Invoice(invoiceId,vendor.Id,vendor.Name,orderId,invoiceDate,resolvedDueDate,number);
            invoice.CapturePaymentTerms(terms, dueDate is not null);
            foreach (var line in facts.Lines)
                invoice.AddLine(line.Receipt.Id,line.Receipt.PurchaseOrderLineId,line.Receipt.ItemId,line.Receipt.Description,line.Quantity,line.Receipt.UnitCost,line.Amount);
            invoice.CaptureCharges(freightAmount, taxAmount);
            s.Payables.Add(invoice); await s.Payables.SaveChangesAsync(ct);
            await RecordPayables(s,invoiceId,invoiceId,verb,request,evaluation,InvoiceEvidence(invoice),ct);
            await RecordPurchase(s,invoiceId,order,verb,request,order.Status,evaluation,new { invoice.Id, invoice.Number, invoice.VendorInvoiceNumber, invoice.Total },ct);
            return invoice;
        },ct);
    }
    private static object InvoiceEvidence(Invoice invoice) => new { invoice.Id, invoice.Number, invoice.VendorId, invoice.VendorName,
        invoice.VendorInvoiceNumber, invoice.Kind, invoice.PurchaseOrderId, invoice.InvoiceDate, invoice.DueDate, invoice.PaymentTermsJson, invoice.DueDateOverridden, invoice.AccountingDate,
        invoice.JournalEntryId, invoice.Status, invoice.GoodsAmount, invoice.FreightAmount, invoice.TaxAmount, invoice.Total,
        ExpenseLines = invoice.ExpenseLines.OrderBy(l => l.LineNumber).Select(l => new { l.Id, l.LineNumber, l.AccountId, l.Description, l.Amount }).ToArray(),
        Lines = invoice.Lines.Select(l => new { l.Id, l.PurchaseReceiptLineId, l.PurchaseOrderLineId, l.ItemId,l.Description,l.Quantity,l.UnitCost,l.Amount }).ToArray() };
    private async Task<DecisionEvaluation> EvaluateInvoice(PurchasingSession s, Invoice invoice, DateOnly date, string verb, CancellationToken ct, bool inspection = false)
    {
        if (verb == "CancelDraftVendorInvoice") return Evaluate(verb,("state",invoice.Status == DocumentStatus.Draft));
        if (invoice.Kind == InvoiceKind.ExpenseBill) return await EvaluateExpenseBill(s, invoice, date, ct, inspection);
        var receiptIds = invoice.Lines.Select(l => l.PurchaseReceiptLineId).ToArray();
        var dates = await s.Purchasing.Receipts.Where(r => r.Lines.Any(l => receiptIds.Contains(l.Id))).Select(r => r.AccountingDate).ToListAsync(ct);
        return Evaluate("PostVendorInvoice", ("state",invoice.Status == DocumentStatus.Draft),
            ("value", MoneyValid(invoice.Total) && invoice.Lines.Count > 0 && invoice.Lines.Sum(l => l.Amount) + invoice.FreightAmount + invoice.TaxAmount == invoice.Total),
            ("date",date != default && date >= invoice.InvoiceDate && dates.All(d => date >= d)),("accounts",await AccountsValid(s,ct,inspection) && await ChargeAccountsValid(s,invoice,ct,inspection)));
    }
    public Task<Guid> PostVendorInvoice(Guid commandId, Guid invoiceId, DateOnly accountingDate, CancellationToken ct = default, Guid? expectedVersion = null) => Run(async s =>
    {
        const string verb = "PostVendorInvoice";
        await Require(verb,invoiceId,ct);
        var request = expectedVersion is null ? Request(new { accountingDate }) : Request(new { accountingDate, expectedVersion });
        var previous = await PreviousPayables(s,commandId,invoiceId,verb,request,ct);
        var invoice = await s.Payables.Invoices.Include(i => i.Lines).Include(i => i.ExpenseLines).SingleOrDefaultAsync(i => i.Id == invoiceId,ct)
            ?? throw new KeyNotFoundException("Vendor invoice was not found.");
        if (previous is not null) return invoice.JournalEntryId!.Value;
        if (expectedVersion is { } version && (version == Guid.Empty || invoice.Version != version))
            throw new DbUpdateConcurrencyException("Vendor invoice changed; reload before posting.");
        var evaluation = Ready(await EvaluateInvoice(s,invoice,accountingDate,verb,ct));
        var j = new DERP.GL.JournalEntry(accountingDate, $"Vendor invoice {invoice.Number}", "payables.invoices", invoiceId.ToString(), accounts.LedgerId, occurrenceDate: invoice.InvoiceDate);
        if (invoice.Kind == InvoiceKind.ExpenseBill)
            foreach (var line in invoice.ExpenseLines.OrderBy(l => l.LineNumber)) j.AddPosting(line.AccountId, line.Amount, 0);
        else j.AddPosting(accounts.ReceivedNotInvoiced, invoice.GoodsAmount, 0);
        if (invoice.FreightAmount > 0) j.AddPosting(accounts.FreightExpense, invoice.FreightAmount, 0);
        if (invoice.TaxAmount > 0) j.AddPosting(accounts.PurchaseTaxExpense, invoice.TaxAmount, 0);
        j.AddPosting(accounts.Payables, 0, invoice.Total);
        await new DERP.GL.GlPosting(authorizer, currentActor, timeProvider, eventPublishers).PostInTransaction(s.Gl, j, ct);
        invoice.Post(j.Id,accountingDate,timeProvider.GetUtcNow(),Actor());
        await s.Payables.SaveChangesAsync(ct);
        await RecordPayables(s,commandId,invoiceId,verb,request,evaluation,InvoiceEvidence(invoice),ct);
        if (invoice.PurchaseOrderId is { } orderId)
        {
            var order = await Order(s,orderId,ct);
            await RecordPurchase(s,commandId,order,verb,request,order.Status,evaluation,new { invoice.Id, invoice.JournalEntryId, invoice.Total },ct);
        }
        return j.Id;
    },ct);
    public Task CancelDraftVendorInvoice(Guid commandId, Guid invoiceId, string reason, CancellationToken ct = default, Guid? expectedVersion = null) => Run(async s =>
    {
        const string verb = "CancelDraftVendorInvoice";
        await Require(verb,invoiceId,ct);
        var request = expectedVersion is null ? Request(new { reason }) : Request(new { reason, expectedVersion });
        if (await PreviousPayables(s,commandId,invoiceId,verb,request,ct) is not null) return true;
        var invoice = await s.Payables.Invoices.Include(i => i.Lines).Include(i => i.ExpenseLines).SingleOrDefaultAsync(i => i.Id == invoiceId,ct)
            ?? throw new KeyNotFoundException("Vendor invoice was not found.");
        if (expectedVersion is { } version && (version == Guid.Empty || invoice.Version != version))
            throw new DbUpdateConcurrencyException("Vendor invoice changed; reload before cancelling.");
        var evaluation = Ready(await EvaluateInvoice(s,invoice,default,verb,ct));
        invoice.Cancel(timeProvider.GetUtcNow(),Actor(),reason);
        await s.Payables.SaveChangesAsync(ct);
        await RecordPayables(s,commandId,invoiceId,verb,request,evaluation,new { Invoice = InvoiceEvidence(invoice), reason },ct);
        if (invoice.PurchaseOrderId is { } orderId)
        {
            var order = await Order(s,orderId,ct);
            await RecordPurchase(s,commandId,order,verb,request,order.Status,evaluation,new { invoice.Id, reason },ct);
        }
        return true;
    },ct);
    public Task<OperationPreview> ExplainPreparation(Guid orderId, string vendorInvoiceNumber, DateOnly invoiceDate, DateOnly? dueDate,
        IReadOnlyDictionary<Guid,decimal>? quantities = null, CancellationToken ct = default, string? paymentTermCode = null,
        decimal freightAmount = 0, decimal taxAmount = 0)
    {
        ArgumentNullException.ThrowIfNull(vendorInvoiceNumber);
        var selected = quantities?.ToDictionary(p => p.Key,p => p.Value);
        return Run(async s =>
        {
            const string verb = "PrepareVendorInvoice";
            var denied = await PreviewPermission("ReadPurchaseOrder", verb, orderId, ct);
            var order = await InspectOrder(s,orderId,ct);
            if (denied is not null) return Preview(orderId, order.Version, verb, denied);
            var terms = paymentTermCode is null ? await TermsForOrder(s, order, ct)
                : (await s.Payables.Set<DERP.PaymentTerms.PaymentTerm>().SingleAsync(t =>
                    t.Code == DERP.PaymentTerms.PaymentTerm.NormalizeCode(paymentTermCode), ct)).Snapshot();
            return Preview(orderId, order.Version, verb,
                (await EvaluateMatching(s,order,invoiceDate,dueDate ?? terms.DueDate(invoiceDate),vendorInvoiceNumber,selected,ct,inspection: true, freightAmount: freightAmount, taxAmount: taxAmount)).Evaluation);
        },ct);
    }
    public Task<OperationPreview> ExplainInvoice(Guid invoiceId, string verb, DateOnly accountingDate = default, CancellationToken ct = default) => Run(async s =>
    {
        if (verb is not ("PostVendorInvoice" or "CancelDraftVendorInvoice")) throw new ArgumentException("Not an invoice verb.");
        var denied = await PreviewPermission("ReadVendorInvoice", verb, invoiceId, ct);
        var invoice = await s.Payables.Invoices.AsNoTracking().Include(i => i.Lines).Include(i => i.ExpenseLines).SingleOrDefaultAsync(i => i.Id == invoiceId,ct)
            ?? throw new KeyNotFoundException("Vendor invoice was not found.");
        return Preview(invoiceId, invoice.Version, verb, denied ?? await EvaluateInvoice(s,invoice,accountingDate,verb,ct,inspection: true));
    },ct);
}
