using DERP.Web.Operations;
using DERP.Payables;
using DERP.Web.Processes;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
namespace DERP.Web.Pages.ProcureToPay.Payments;
public sealed class DetailsModel(PayablesDbContext db, WebBusinessOperations processes, TimeProvider clock,
    DERP.Abstractions.IOperationAuthorizer authorizer) : WritePageModel
{
    public Payment Document { get; private set; } = null!;
    public IReadOnlyList<PaymentApplication> Applications { get; private set; } = [];
    public override OperationFailure? Failure => BlockedDecision is { } decision && BlockedOperation is { } operation
        ? OrderFinanceFailure.Describe(operation, decision) : null;
    public OperationForm PostingLesson { get; } = new("PostVendorPayment", "Post payment", "Record paid cash",
        "Confirm the money has been paid. Posting debits Accounts payable and credits Cash atomically and locks this payment. It does not send money, charge a card or settle an invoice.",
        "The posted amount remains on account until explicitly applied to an invoice. Assign it on the purchase order separately when funding is needed; assignment is not settlement.");
    [BindProperty] public Guid CommandId { get; set; }
    [BindProperty] public DateOnly Date { get; set; }
    public decimal Unapplied => Document.Amount - Applications.Sum(a => a.Amount);
    public async Task<IActionResult> OnGetAsync(Guid id, CancellationToken ct)
    {
        if (!await authorizer.IsAllowed("ReadVendorPayment", id, ct)) return StatusCode(403);
        CommandId = Guid.NewGuid();
        Date = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        return await Load(id, ct) ? Page() : NotFound();
    }
    public async Task<IActionResult> OnPostAsync(Guid id, CancellationToken ct)
    {
        if (!await authorizer.IsAllowed("ReadVendorPayment", id, ct)) return StatusCode(403);
        if (!await Load(id, ct)) return NotFound();
        if (!ModelState.IsValid) return Page();
        bool saved;
        try { saved = await TryWriteAsync(async () =>
        {
            if (CommandId == Guid.Empty || Date == default) throw new ArgumentException("A command ID and accounting date are required.");
            var workflow = await processes.Payables(true, ct, cash: true);
            await workflow.PostVendorPayment(CommandId, id, Date, ct);
        }); }
        catch (UnauthorizedAccessException) { return StatusCode(403); }
        return saved ? RedirectToPage(new { id }) : Page();
    }
    private async Task<bool> Load(Guid id, CancellationToken ct)
    {
        Document = (await db.Payments.AsNoTracking().SingleOrDefaultAsync(d => d.Id == id, ct))!;
        if (Document is null) return false;
        Applications = await db.Applications.AsNoTracking().Where(a => a.PaymentId == id).OrderBy(a => a.ApplicationDate).ToListAsync(ct);
        return true;
    }
}
