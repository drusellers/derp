using DERP.Abstractions;
using DERP.GL;
using DERP.Payables;
using Microsoft.EntityFrameworkCore;

namespace DERP.ProcureToPay;

public sealed record ExpenseBillLine(Guid AccountId, string Description, decimal Amount);

public sealed partial class PurchasingAccounting
{
    public Task<Invoice> PrepareExpenseBill(Guid invoiceId, Guid vendorId, string vendorInvoiceNumber,
        DateOnly invoiceDate, IReadOnlyList<ExpenseBillLine> lines, DateOnly? dueDate = null,
        string? paymentTermCode = null, CancellationToken ct = default)
    {
        CommandId(invoiceId); CommandId(vendorId);
        ArgumentNullException.ThrowIfNull(lines);
        var selected = lines.ToArray();
        if (selected.Any(l => l is null)) throw new ArgumentException("Expense lines cannot contain null entries.");
        if (selected.Length is < 1 or > 100) throw new ArgumentException("Supply 1–100 expense lines.");
        var number = vendorInvoiceNumber?.Trim() ?? "";
        var termCode = paymentTermCode is null ? null : DERP.PaymentTerms.PaymentTerm.NormalizeCode(paymentTermCode);
        var request = Request(new { vendorId, number, invoiceDate, dueDate, termCode,
            Lines = selected.Select(l => new { l.AccountId, Description = l.Description?.Trim(), Amount = Decimal(l.Amount) }).ToArray() });
        return Run(async s =>
        {
            const string verb = "PrepareExpenseBill";
            await Require(verb, vendorId, ct); await Require(verb, invoiceId, ct);
            if (await PreviousPayables(s, invoiceId, invoiceId, verb, request, ct) is not null)
            {
                await Require("ReadVendorInvoice", invoiceId, ct);
                return await s.Payables.Invoices.Include(i => i.ExpenseLines).SingleAsync(i => i.Id == invoiceId, ct);
            }
            await Require("ReadVendor", vendorId, ct);
            var vendor = await s.Vendors.Vendors.AsNoTracking().SingleOrDefaultAsync(v => v.Id == vendorId, ct)
                ?? throw new KeyNotFoundException("Vendor was not found.");
            var terms = termCode is null ? await DefaultTerms(s, vendorId, ct)
                : (await s.Payables.Set<DERP.PaymentTerms.PaymentTerm>().AsNoTracking().SingleOrDefaultAsync(t => t.Code == termCode, ct)
                    ?? throw new ArgumentException("Payment term was not found.")).Snapshot();
            var due = dueDate ?? terms.DueDate(invoiceDate);
            var eligible = await ExpenseAccountsValid(s, selected.Select(l => l.AccountId).ToArray(), ct, inspection: true);
            decimal total;
            try { total = selected.Sum(l => l.Amount); }
            catch (OverflowException) { throw new ArgumentException("Bill total exceeds supported money precision."); }
            var evaluation = Ready(Evaluate(verb, ("vendor", vendor.IsActive),
                ("date", invoiceDate != default && due >= invoiceDate),
                ("number", number.Length is > 0 and <= 200 && !await s.Payables.Invoices.AnyAsync(i =>
                    i.VendorId == vendorId && i.VendorInvoiceNumber == number && i.Status != DocumentStatus.Cancelled, ct)),
                ("value", MoneyValid(total) && selected.All(l => MoneyValid(l.Amount)
                    && !string.IsNullOrWhiteSpace(l.Description) && l.Description.Trim().Length <= 200)),
                ("accounts", eligible)));
            var invoice = Invoice.ExpenseBill(invoiceId, vendorId, vendor.Name, invoiceDate, due, number);
            invoice.CapturePaymentTerms(terms, dueDate is not null);
            foreach (var line in selected) invoice.AddExpenseLine(line.AccountId, line.Description, line.Amount);
            s.Payables.Add(invoice); await s.Payables.SaveChangesAsync(ct);
            await RecordPayables(s, invoiceId, invoiceId, verb, request, evaluation, InvoiceEvidence(invoice), ct);
            return invoice;
        }, ct);
    }

    private async Task<bool> PaymentAccountsValid(PurchasingSession s, CancellationToken ct, bool inspection)
    {
        var ids = new[] { accounts.Payables, accounts.Cash };
        if (ids.Contains(Guid.Empty) || ids.Distinct().Count() != 2) return false;
        foreach (var id in ids) await Require("ReadAccount", id, ct);
        var rows = inspection
            ? await s.Gl.Accounts.AsNoTracking().Where(a => ids.Contains(a.Id)).ToListAsync(ct)
            : await s.Gl.Accounts.FromSqlInterpolated($"SELECT * FROM gl.accounts WHERE id = ANY({ids}) ORDER BY id FOR SHARE").ToListAsync(ct);
        return rows.Count == 2 && rows.All(a => a.IsActive && a.Type == (a.Id == accounts.Payables ? AccountType.Liability : AccountType.Asset));
    }

    private async Task<bool> ExpenseAccountsValid(PurchasingSession s, Guid[] ids, CancellationToken ct, bool inspection)
    {
        ids = ids.Distinct().OrderBy(id => id).ToArray();
        foreach (var id in ids) await Require("ReadAccount", id, ct);
        if (ids.Length == 0 || ids.Contains(Guid.Empty)) return false;
        var rows = inspection
            ? await s.Gl.Accounts.AsNoTracking().Where(a => ids.Contains(a.Id)).ToListAsync(ct)
            : await s.Gl.Accounts.FromSqlInterpolated($"SELECT * FROM gl.accounts WHERE id = ANY({ids}) ORDER BY id FOR SHARE").ToListAsync(ct);
        return rows.Count == ids.Length && rows.All(a => a.IsActive && a.Type == AccountType.Expense);
    }

    private async Task<DecisionEvaluation> EvaluateExpenseBill(PurchasingSession s, Invoice invoice, DateOnly date,
        CancellationToken ct, bool inspection)
    {
        var eligible = await ExpenseAccountsValid(s, invoice.ExpenseLines.Select(l => l.AccountId).ToArray(), ct, inspection);
        await Require("ReadAccount", accounts.Payables, ct);
        var ap = inspection
            ? await s.Gl.Accounts.AsNoTracking().SingleOrDefaultAsync(a => a.Id == accounts.Payables, ct)
            : await s.Gl.Accounts.FromSqlInterpolated($"SELECT * FROM gl.accounts WHERE id = {accounts.Payables} FOR SHARE").SingleOrDefaultAsync(ct);
        return Evaluate("PostVendorInvoice", ("state", invoice.Status == DocumentStatus.Draft),
            ("value", invoice.Kind == InvoiceKind.ExpenseBill && invoice.PurchaseOrderId is null && invoice.Lines.Count == 0
                && invoice.FreightAmount == 0 && invoice.TaxAmount == 0 && invoice.ExpenseLines.Count > 0
                && MoneyValid(invoice.Total) && invoice.ExpenseLines.Sum(l => l.Amount) == invoice.Total),
            ("date", date != default && date >= invoice.InvoiceDate),
            ("accounts", eligible && ap is { IsActive: true, Type: AccountType.Liability }));
    }
}
