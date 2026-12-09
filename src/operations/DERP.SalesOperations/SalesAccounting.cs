using DERP.Abstractions;
using DERP.Data;
using DERP.GL;
using DERP.Receivables;
using DERP.Sales;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DERP.OrderToCash;

public sealed record AccountingAccounts(Guid Receivables, Guid Revenue, Guid Cash, Guid TaxPayable = default, Guid ShippingRevenue = default, Guid LedgerId = default);
public sealed record OpenInvoice(Guid InvoiceId, string Number, DateOnly DueDate, decimal Original, decimal Remaining);
public sealed record UnappliedReceipt(Guid ReceiptId, string Number, decimal Original, decimal Remaining);
public sealed record CustomerStatement(IReadOnlyList<OpenInvoice> Invoices, IReadOnlyList<UnappliedReceipt> Receipts)
{
    public decimal Balance => Invoices.Sum(i => i.Remaining) - Receipts.Sum(r => r.Remaining);
}
public sealed record ReceivablesReconciliation(DateOnly AsOf, decimal Subledger, decimal GeneralLedger)
{
    public decimal Difference => Subledger - GeneralLedger;
}

/// <summary>Single-company, untaxed service sales. See docs/accounting-flow.md.</summary>
public sealed partial class SalesAccounting(
    NpgsqlDataSource dataSource, AccountingAccounts accounts, TimeProvider timeProvider, ICurrentActor currentActor,
    IOperationAuthorizer authorizer, DERP.Tax.ITaxProvider? taxProvider = null, IFreightProvider? freightProvider = null,
    Func<IReadOnlyList<FreightCarrier>>? freightCatalog = null,
    Func<IReadOnlyList<ShipViaPolicy>>? shipViaCatalog = null, DERP.Abstractions.Events.IEventPublisherFactory? eventPublishers = null)
{
    /// <summary>Null quantities bills all remaining quantities. Draft invoices reserve billable quantities too.
    /// Reuse the caller-generated invoice ID when retrying the same request.</summary>
    public Task<Invoice> PrepareInvoice(Guid invoiceId, Guid orderId, DateOnly invoiceDate, DateOnly? dueDate = null,
        IReadOnlyDictionary<Guid, decimal>? quantities = null, CancellationToken ct = default, string? paymentTermCode = null) => Run(async session =>
    {
        await RequirePermission("PrepareInvoice", orderId, ct);
        var selection = quantities?.OrderBy(q => q.Key).Select(q => new { q.Key, Quantity = Normalize(q.Value) }).ToArray();
        var request = paymentTermCode is null
            ? System.Text.Json.JsonSerializer.Serialize(new { orderId, invoiceDate, dueDate, Quantities = selection })
            : System.Text.Json.JsonSerializer.Serialize(new { orderId, invoiceDate, dueDate, paymentTermCode, Quantities = selection });
        await Previous(session, invoiceId, orderId, "PrepareInvoice", request, ct);
        var rm = session.Receivables;
        var existing = await rm.Invoices.Include(i => i.Lines).SingleOrDefaultAsync(i => i.Id == invoiceId, ct);
        if (existing is not null)
        {
            if (existing.SalesOrderId != orderId || existing.InvoiceDate != invoiceDate || dueDate is not null && existing.DueDate != dueDate
                || quantities is not null && (quantities.Count != existing.Lines.Count
                    || existing.Lines.Any(l => !quantities.TryGetValue(l.SalesOrderLineId, out var q) || q != l.Quantity)))
                throw new InvalidOperationException("Invoice ID already belongs to a different request.");
            if (existing.Status == DocumentStatus.Cancelled) throw new InvalidOperationException("Invoice was cancelled; use a new invoice ID.");
            return existing;
        }
        var order = await session.Sales.SalesOrders.Include(o => o.Lines).SingleAsync(o => o.Id == orderId, ct);
        var customer = await session.Customers.Customers.SingleAsync(c => c.Id == order.CustomerId, ct);
        var preparation = await EvaluatePreparation(session, order, quantities, true, ct);
        var evaluation = RequireReady("PrepareInvoice", preparation.Evaluation);
        var terms = paymentTermCode is null ? await TermsForOrder(session, order, ct)
            : (await session.Receivables.Set<DERP.PaymentTerms.PaymentTerm>().SingleAsync(t =>
                t.Code == DERP.PaymentTerms.PaymentTerm.NormalizeCode(paymentTermCode), ct)).Snapshot();
        var invoice = new Invoice(invoiceId, customer.Id, customer.Name, order.Id, invoiceDate, dueDate ?? terms.DueDate(invoiceDate));
        invoice.CapturePaymentTerms(terms, dueDate is not null);
        foreach (var selectedLine in preparation.Lines.OrderBy(l => l.Line.LineNumber))
        {
            var line = selectedLine.Line;
            var item = await session.Inventory.Items.SingleAsync(i => i.Id == line.ItemId, ct);
            invoice.AddLine(line.Id, item.Id, item.Name, selectedLine.Quantity, line.UnitPrice);
        }
        await AllocateCharges(session, order, invoice, ct);
        // SaveChanges rejects empty invoices. Inactive customers may still be billed for existing orders.
        rm.Add(invoice);
        await rm.SaveChangesAsync(ct);
        await Record(session, invoiceId, order.Id, "PrepareInvoice", request, order.Status, order.Status,
            evaluation, ct);
        return invoice;
    }, ct);

    public Task<Guid> PostInvoice(Guid invoiceId, DateOnly accountingDate, CancellationToken ct = default) => Run(async session =>
    {
        await RequirePermission("PostInvoice", invoiceId, ct);
        var invoice = await session.Receivables.Invoices.Include(i => i.Lines).SingleAsync(i => i.Id == invoiceId, ct);
        if (invoice.Status == DocumentStatus.Posted)
        {
            if (invoice.AccountingDate != accountingDate) throw new InvalidOperationException("Invoice was posted on another accounting date.");
            return invoice.JournalEntryId!.Value;
        }
        var evaluation = RequireReady("PostInvoice", await EvaluateInvoice(session, invoice, "PostInvoice", true, ct));
        var journal = new JournalEntry(accountingDate, $"Invoice {invoice.Number}", "receivables", invoice.Id.ToString(), accounts.LedgerId, occurrenceDate: invoice.InvoiceDate);
        journal.AddPosting(accounts.Receivables, invoice.Total, 0);
        if (invoice.Subtotal > 0) journal.AddPosting(accounts.Revenue, 0, invoice.Subtotal);
        if (invoice.TaxAmount > 0) journal.AddPosting(accounts.TaxPayable, 0, invoice.TaxAmount);
        if (invoice.ShippingAmount > 0) journal.AddPosting(accounts.ShippingRevenue, 0, invoice.ShippingAmount);
        var now = timeProvider.GetUtcNow();
        var actor = Actor();
        await new GlPosting(authorizer, currentActor, timeProvider, eventPublishers).PostInTransaction(session.Gl, journal, ct);
        invoice.Post(journal.Id, accountingDate, now, actor);
        await session.Receivables.SaveChangesAsync(ct);
        var order = await session.Sales.SalesOrders.SingleAsync(o => o.Id == invoice.SalesOrderId, ct);
        await Record(session, journal.Id, order.Id, "PostInvoice", $"{invoiceId}:{accountingDate:O}", order.Status, order.Status,
            evaluation, ct);
        return journal.Id;
    }, ct);

    public Task<Receipt> CreateReceipt(Guid receiptId, Guid customerId, DateOnly receiptDate, decimal amount,
        string reference, CancellationToken ct = default) => CreateReceipt(receiptId, customerId, receiptDate, amount, reference, null, ct);

    public Task<Receipt> CreateReceipt(Guid receiptId, Guid customerId, DateOnly receiptDate, decimal amount,
        string reference, Guid? sourceOrderId, CancellationToken ct = default) => Run(async session =>
    {
        await RequirePermission("RecordReceipt", customerId, ct);
        if (sourceOrderId is { } orderId)
        {
            await RequirePermission("ReadOrder", orderId, ct);
            var origin = await session.Sales.SalesOrders.AsNoTracking().SingleOrDefaultAsync(o => o.Id == orderId, ct);
            if (origin is null || origin.CustomerId != customerId)
                throw new ArgumentException("Source order must belong to this customer.");
        }
        var existing = await session.Receivables.Receipts.SingleOrDefaultAsync(r => r.Id == receiptId, ct);
        if (existing is not null)
        {
            if (existing.CustomerId != customerId || existing.ReceiptDate != receiptDate || existing.Amount != amount || existing.Reference != reference || existing.SourceOrderId != sourceOrderId)
                throw new InvalidOperationException("Receipt ID already belongs to a different request.");
            return existing;
        }
        Decide("RecordReceipt", ("customer", await session.Customers.Customers.AnyAsync(c => c.Id == customerId, ct)),
            ("values", receiptDate != default && MoneyValid(amount) && !string.IsNullOrWhiteSpace(reference) && reference.Length <= 200));
        var receipt = new Receipt(receiptId, customerId, receiptDate, amount, reference, sourceOrderId);
        session.Receivables.Add(receipt);
        await session.Receivables.SaveChangesAsync(ct);
        return receipt;
    }, ct);

    public Task<Guid> PostReceipt(Guid receiptId, DateOnly accountingDate, CancellationToken ct = default) => Run(async session =>
    {
        await RequirePermission("PostReceipt", receiptId, ct);
        var receipt = await session.Receivables.Receipts.SingleAsync(r => r.Id == receiptId, ct);
        if (receipt.Status == DocumentStatus.Posted)
        {
            if (receipt.AccountingDate != accountingDate) throw new InvalidOperationException("Receipt was posted on another accounting date.");
            return receipt.JournalEntryId!.Value;
        }
        Decide("PostReceipt", ("state", receipt.Status == DocumentStatus.Draft), ("accounts", await AccountsValid(session, ct)));
        var journal = new JournalEntry(accountingDate, $"Receipt {receipt.Number}", "receivables", receipt.Id.ToString(), accounts.LedgerId, occurrenceDate: receipt.ReceiptDate);
        journal.AddPosting(accounts.Cash, receipt.Amount, 0);
        journal.AddPosting(accounts.Receivables, 0, receipt.Amount);
        var now = timeProvider.GetUtcNow();
        var actor = Actor();
        await new GlPosting(authorizer, currentActor, timeProvider, eventPublishers).PostInTransaction(session.Gl, journal, ct);
        receipt.Post(journal.Id, accountingDate, now, actor);
        await session.Receivables.SaveChangesAsync(ct);
        return journal.Id;
    }, ct);

    public Task<ReceiptApplication> ApplyReceipt(Guid applicationId, Guid invoiceId, Guid receiptId, decimal amount,
        DateOnly applicationDate, CancellationToken ct = default) => Run(async session =>
    {
        await RequirePermission("ApplyReceipt", invoiceId, ct);
        await RequirePermission("ApplyReceipt", receiptId, ct);
        var existing = await session.Receivables.Applications.SingleOrDefaultAsync(a => a.Id == applicationId, ct);
        if (existing is not null)
        {
            if (existing.InvoiceId != invoiceId || existing.ReceiptId != receiptId || existing.Amount != amount || existing.ApplicationDate != applicationDate)
                throw new InvalidOperationException("Application ID already belongs to a different request.");
            return existing;
        }
        var invoice = await session.Receivables.Invoices.SingleAsync(i => i.Id == invoiceId, ct);
        // Match fulfillment/assignment lock ordering: source order, then counterparty fence.
        await session.Sales.SalesOrders.FromSqlInterpolated($"SELECT * FROM sales.sales_orders WHERE id = {invoice.SalesOrderId} FOR UPDATE")
            .SingleAsync(ct);
        await FenceCredit(session, invoice.CustomerId, ct);
        var receipt = await session.Receivables.Receipts.SingleAsync(r => r.Id == receiptId, ct);
        var appliedInvoice = await session.Receivables.Applications.Where(a => a.InvoiceId == invoiceId).SumAsync(a => a.Amount, ct);
        var appliedReceipt = await session.Receivables.Applications.Where(a => a.ReceiptId == receiptId).SumAsync(a => a.Amount, ct);
        var evaluation = Decide("ApplyReceipt", ("documents", invoice.Status == DocumentStatus.Posted && receipt.Status == DocumentStatus.Posted),
            ("customer", invoice.CustomerId == receipt.CustomerId),
            ("date", applicationDate != default && applicationDate >= invoice.AccountingDate && applicationDate >= receipt.AccountingDate),
            ("amount", MoneyValid(amount) && amount <= invoice.Total - appliedInvoice && amount <= receipt.Amount - appliedReceipt));
        var application = new ReceiptApplication(applicationId, invoiceId, receiptId, amount, applicationDate);
        session.Receivables.Add(application);
        await session.Receivables.SaveChangesAsync(ct);
        var order = await session.Sales.SalesOrders.SingleAsync(o => o.Id == invoice.SalesOrderId, ct);
        await Record(session, applicationId, order.Id, "ApplyReceipt", applicationId.ToString(), order.Status, order.Status,
            evaluation, ct);
        return application;
    }, ct);

    public Task<CustomerStatement> Statement(Guid customerId, DateOnly asOf, CancellationToken ct = default) => Run(async session =>
    {
        var rm = session.Receivables;
        await RequirePermission("Statement", customerId, ct);
        var invoices = await rm.Invoices.Where(i => i.CustomerId == customerId && i.Status == DocumentStatus.Posted && i.AccountingDate <= asOf)
            .OrderBy(i => i.DueDate).ThenBy(i => i.Number).Select(i => new OpenInvoice(i.Id, i.Number, i.DueDate, i.Total,
                i.Total - rm.Applications.Where(a => a.InvoiceId == i.Id && a.ApplicationDate <= asOf).Sum(a => a.Amount))).ToListAsync(ct);
        var receipts = await rm.Receipts.Where(r => r.CustomerId == customerId && r.Status == DocumentStatus.Posted && r.AccountingDate <= asOf)
            .OrderBy(r => r.Number).Select(r => new UnappliedReceipt(r.Id, r.Number, r.Amount,
                r.Amount - rm.Applications.Where(a => a.ReceiptId == r.Id && a.ApplicationDate <= asOf).Sum(a => a.Amount))).ToListAsync(ct);
        return new CustomerStatement(invoices.Where(i => i.Remaining != 0).ToList(), receipts.Where(r => r.Remaining != 0).ToList());
    }, ct);

    public Task<ReceivablesReconciliation> Reconcile(DateOnly asOf, CancellationToken ct = default) => Run(async session =>
    {
        var rm = session.Receivables;
        await RequirePermission("Reconcile", Guid.Empty, ct);
        var invoices = await rm.Invoices.Where(i => i.Status == DocumentStatus.Posted && i.AccountingDate <= asOf).SumAsync(i => i.Total, ct);
        var receipts = await rm.Receipts.Where(r => r.Status == DocumentStatus.Posted && r.AccountingDate <= asOf).SumAsync(r => r.Amount, ct);
        var gl = await session.Gl.Postings.Where(p => p.AccountId == accounts.Receivables
                && session.Gl.JournalEntries.Any(j => j.Id == p.JournalEntryId && j.Status == JournalEntryStatus.Posted && j.AccountingDate <= asOf))
            .SumAsync(p => p.Debit - p.Credit, ct);
        return new ReceivablesReconciliation(asOf, invoices - receipts, gl);
    }, ct);

    private string Actor() => !string.IsNullOrWhiteSpace(currentActor.ActorId)
        ? currentActor.ActorId : throw new InvalidOperationException("A posting actor is required.");

    private static bool MoneyValid(decimal amount) => amount > 0 && amount <= 99999999999999999.99m && decimal.Round(amount, 2) == amount;

    private async Task<bool> AccountsValid(AccountingSession session, CancellationToken ct)
    {
        if (accounts.Receivables == accounts.Cash || accounts.Receivables == accounts.Revenue || accounts.Cash == accounts.Revenue)
            return false;
        var required = new Dictionary<Guid, AccountType>
        {
            [accounts.Receivables] = AccountType.Asset, [accounts.Revenue] = AccountType.Revenue, [accounts.Cash] = AccountType.Asset
        };
        var stored = await session.Gl.Accounts.Where(a => required.Keys.Contains(a.Id) && a.IsActive).ToListAsync(ct);
        return stored.Count == 3 && stored.All(a => required[a.Id] == a.Type);
    }

    private async Task<T> Run<T>(Func<AccountingSession, Task<T>> operation, CancellationToken ct, bool shipping = false)
    {
        var audit = new AuditingSaveChangesInterceptor(timeProvider, currentActor);
        for (var attempt = 0; ; attempt++)
        {
            await using var session = await AccountingSession.Open(dataSource, audit, ct, shipping);
            try
            {
                var result = await operation(session);
                await session.Commit(ct);
                return result;
            }
            catch (Exception ex) when (attempt < 3 && Retryable(ex))
            {
                // Dispose/rollback this entire unit of work; never reuse failed tracked state.
            }
        }
    }

    private static bool Retryable(Exception ex)
    {
        // Npgsql's execution strategy can wrap a DbUpdateException in InvalidOperationException.
        // A concurrent insert of the same caller ID can also report a unique violation rather
        // than a serialization failure. Re-read in a fresh transaction to verify the request.
        for (Exception? cause = ex; cause is not null; cause = cause.InnerException)
            if (cause is PostgresException { SqlState: "40001" or "40P01" or "23505" } || cause is DbUpdateConcurrencyException) return true;
        return false;
    }
}
