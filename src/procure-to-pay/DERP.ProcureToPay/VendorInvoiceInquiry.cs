using DERP.GL;
using DERP.Payables;
using Microsoft.EntityFrameworkCore;

namespace DERP.ProcureToPay;

public sealed record BillVendorChoice(Guid Id, string Number, string Name);
public sealed record BillAccountChoice(Guid Id, string Number, string Name);
public sealed record ExpenseBillOptions(IReadOnlyList<BillVendorChoice> Vendors, IReadOnlyList<BillAccountChoice> Accounts);
public sealed record VendorInvoiceSummary(Guid Id, string Number, string VendorInvoiceNumber, Guid VendorId, string VendorName,
    InvoiceKind Kind, Guid? PurchaseOrderId, DocumentStatus Status, DateOnly InvoiceDate, DateOnly DueDate, decimal Total, decimal? Remaining, Guid Version);

public sealed partial class PurchasingAccounting
{
    public Task<Payment> GetVendorPayment(Guid id, CancellationToken ct = default) => Run(async s =>
    {
        await Require("ReadVendorPayment", id, ct);
        return await s.Payables.Payments.AsNoTracking().SingleOrDefaultAsync(p => p.Id == id, ct)
            ?? throw new KeyNotFoundException("Vendor payment was not found.");
    }, ct);

    public Task<Invoice> GetVendorInvoice(Guid id, CancellationToken ct = default) => Run(async s =>
    {
        await Require("ReadVendorInvoice", id, ct);
        return await s.Payables.Invoices.AsNoTracking().Include(i => i.Lines).Include(i => i.ExpenseLines)
            .SingleOrDefaultAsync(i => i.Id == id, ct) ?? throw new KeyNotFoundException("Vendor invoice was not found.");
    }, ct);

    public Task<IReadOnlyList<VendorInvoiceSummary>> ListVendorInvoices(Guid? vendorId = null, DocumentStatus? status = null,
        int limit = 50, int offset = 0, CancellationToken ct = default) => Run<IReadOnlyList<VendorInvoiceSummary>>(async s =>
    {
        await Require("ListVendorInvoices", Guid.Empty, ct);
        if (limit is < 1 or > 100 || offset is < 0 or > 1000000 || status is { } value && !Enum.IsDefined(value))
            throw new ArgumentException("Use a limit of 1–100, a nonnegative offset up to 1000000 and a valid status.");
        var query = s.Payables.Invoices.AsNoTracking().AsQueryable();
        if (vendorId is not null) query = query.Where(i => i.VendorId == vendorId);
        if (status is not null) query = query.Where(i => i.Status == status);
        var rows = await query.OrderByDescending(i => i.InvoiceDate).ThenByDescending(i => i.Id).Skip(offset).Take(limit)
            .Select(i => new VendorInvoiceSummary(i.Id, i.Number, i.VendorInvoiceNumber, i.VendorId, i.VendorName,
                i.Kind, i.PurchaseOrderId, i.Status, i.InvoiceDate, i.DueDate, i.Total,
                i.Status == DocumentStatus.Posted ? i.Total - s.Payables.Applications.Where(a => a.InvoiceId == i.Id).Sum(a => a.Amount) : null, i.Version)).ToListAsync(ct);
        foreach (var row in rows) await Require("ReadVendorInvoice", row.Id, ct);
        return rows;
    }, ct);

    public Task<ExpenseBillOptions> ExpenseBillSetup(string? vendorSearch = null, string? accountSearch = null,
        int limit = 50, CancellationToken ct = default) => Run(async s =>
    {
        await Require("ReadVendor", Guid.Empty, ct);
        await Require("ReadAccount", Guid.Empty, ct);
        if (limit is < 1 or > 100 || vendorSearch?.Length > 200 || accountSearch?.Length > 200)
            throw new ArgumentException("Use a limit of 1–100 and search text up to 200 characters.");
        var vendors = s.Vendors.Vendors.AsNoTracking().Where(v => v.IsActive);
        if (!string.IsNullOrWhiteSpace(vendorSearch))
        {
            var term = vendorSearch.Trim().ToUpperInvariant();
            vendors = vendors.Where(v => v.Number.ToUpper().Contains(term) || v.Name.ToUpper().Contains(term));
        }
        var accounts = s.Gl.Accounts.AsNoTracking().Where(a => a.IsActive && a.Type == AccountType.Expense);
        if (!string.IsNullOrWhiteSpace(accountSearch))
        {
            var term = accountSearch.Trim().ToUpperInvariant();
            accounts = accounts.Where(a => a.Number.ToUpper().Contains(term) || a.Name.ToUpper().Contains(term));
        }
        var vendorRows = await vendors.OrderBy(v => v.Number).ThenBy(v => v.Id).Take(limit)
            .Select(v => new BillVendorChoice(v.Id, v.Number, v.Name)).ToListAsync(ct);
        var accountRows = await accounts.OrderBy(a => a.Number).ThenBy(a => a.Id).Take(limit)
            .Select(a => new BillAccountChoice(a.Id, a.Number, a.Name)).ToListAsync(ct);
        foreach (var row in vendorRows) await Require("ReadVendor", row.Id, ct);
        foreach (var row in accountRows) await Require("ReadAccount", row.Id, ct);
        return new ExpenseBillOptions(vendorRows, accountRows);
    }, ct);
}
