using DERP.Web.Operations;
using DERP.Receivables;
using DERP.Web.Processes;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
namespace DERP.Web.Pages.OrderToCash.Receipts;
public sealed class DetailsModel(ReceivablesDbContext db, WebBusinessOperations processes, TimeProvider clock,
    DERP.Abstractions.IOperationAuthorizer authorizer) : WritePageModel
{
    public Receipt Document { get; private set; } = null!;
    public IReadOnlyList<ReceiptApplication> Applications { get; private set; } = [];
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
        foreach (var invoiceId in Applications.Select(a => a.InvoiceId).Distinct())
            if (!await authorizer.IsAllowed("ReadInvoice", invoiceId, ct))
                throw new UnauthorizedAccessException("Receipt applications access denied.");
        return true;
    }
}
