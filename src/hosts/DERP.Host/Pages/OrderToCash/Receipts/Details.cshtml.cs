using DERP.Web.Operations;
using DERP.Receivables;
using DERP.Web.Processes;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
namespace DERP.Web.Pages.OrderToCash.Receipts;
public sealed class DetailsModel(ReceivablesDbContext db, WebBusinessOperations processes, TimeProvider clock,
    DERP.Abstractions.IOperationAuthorizer authorizer, DERP.Customers.CustomersDbContext parties,
    DERP.Sales.SalesDbContext orders) : WritePageModel
{
    public Receipt Document { get; private set; } = null!;
    public IReadOnlyList<ReceiptApplication> Applications { get; private set; } = [];
    public string? CounterpartyLabel { get; private set; }
    public string? SourceOrderLabel { get; private set; }
    public IReadOnlyDictionary<Guid, string> InvoiceNumbers { get; private set; } = new Dictionary<Guid, string>();
    public override OperationFailure? Failure => BlockedDecision is { } decision && BlockedOperation is { } operation
        ? OrderFinanceFailure.Describe(operation, decision) : null;
    public OperationForm PostingLesson { get; } = new("PostReceipt", "Post receipt", "Record received cash",
        "Confirm the money has arrived. Posting debits Cash and credits Accounts receivable atomically and locks this receipt. It does not charge a card, contact a bank or settle an invoice. Keep expected money in draft.",
        "The posted amount remains on account until explicitly applied to an invoice. For order funding, assign the posted receipt on the sales order separately; assignment is not settlement.");
    [BindProperty] public DateOnly Date { get; set; }
    public decimal Unapplied => Document.Amount - Applications.Sum(a => a.Amount);
    public async Task<IActionResult> OnGetAsync(Guid id, CancellationToken ct)
    {
        if (!await CanRead(id, ct)) return StatusCode(403);
        Date = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        try { return await Load(id, ct) ? Page() : NotFound(); }
        catch (UnauthorizedAccessException) { return StatusCode(403); }
    }
    public async Task<IActionResult> OnPostAsync(Guid id, CancellationToken ct)
    {
        if (!await CanRead(id, ct)) return StatusCode(403);
        try { if (!await Load(id, ct)) return NotFound(); }
        catch (UnauthorizedAccessException) { return StatusCode(403); }
        if (!ModelState.IsValid) return Page();
        bool saved;
        try { saved = await TryWriteAsync(async () =>
        {
            if (Date == default) throw new ArgumentException("An accounting date is required.");
            var workflow = await processes.Sales(true, ct);
            await workflow.PostReceipt(id, Date, ct);
        }); }
        catch (UnauthorizedAccessException) { return StatusCode(403); }
        return saved ? RedirectToPage(new { id }) : Page();
    }
    private Task<bool> CanRead(Guid id, CancellationToken ct) => authorizer.IsAllowed("ReadReceipt", id, ct);
    private async Task<bool> Load(Guid id, CancellationToken ct)
    {
        Document = (await db.Receipts.AsNoTracking().SingleOrDefaultAsync(d => d.Id == id, ct))!;
        if (Document is null) return false;
        Applications = await db.Applications.AsNoTracking().Where(a => a.ReceiptId == id).OrderBy(a => a.ApplicationDate).ToListAsync(ct);
        // Check access before reading labels. Missing and denied references have the same presentation.
        CounterpartyLabel = await authorizer.IsAllowed("ReadCustomer", Document.CustomerId, ct)
            ? await parties.Customers.AsNoTracking().Where(p => p.Id == Document.CustomerId)
                .Select(p => p.Number + " · " + p.Name).SingleOrDefaultAsync(ct) : null;
        SourceOrderLabel = null;
        if (Document.SourceOrderId is { } orderId && await authorizer.IsAllowed("ReadOrder", orderId, ct))
            SourceOrderLabel = await orders.SalesOrders.AsNoTracking().Where(o => o.Id == orderId)
                .Select(o => o.Number).SingleOrDefaultAsync(ct);
        var allowedInvoices = new List<Guid>();
        foreach (var invoiceId in Applications.Select(a => a.InvoiceId).Distinct())
            if (await authorizer.IsAllowed("ReadInvoice", invoiceId, ct)) allowedInvoices.Add(invoiceId);
        InvoiceNumbers = allowedInvoices.Count == 0 ? new Dictionary<Guid, string>()
            : await db.Invoices.AsNoTracking().Where(i => allowedInvoices.Contains(i.Id))
                .ToDictionaryAsync(i => i.Id, i => i.Number, ct);
        return true;
    }
}
