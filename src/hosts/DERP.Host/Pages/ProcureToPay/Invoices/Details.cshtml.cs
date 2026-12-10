using DERP.Web.Operations;
using System.ComponentModel.DataAnnotations;
using DERP.Payables;
using DERP.Web.Processes;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
namespace DERP.Web.Pages.ProcureToPay.Invoices;
public sealed record ApplicationRow(Guid PaymentId, DateOnly Date, decimal Amount);
public sealed class DetailsModel(PayablesDbContext db, DERP.GL.GlDbContext gl, WebBusinessOperations processes, TimeProvider clock,
    DERP.Abstractions.IOperationAuthorizer authorizer) : WritePageModel
{
    public Invoice Invoice { get; private set; } = null!;
    public IReadOnlyList<ApplicationRow> Applications { get; private set; } = [];
    public IReadOnlyDictionary<Guid, string> ExpenseAccountNames { get; private set; } = new Dictionary<Guid, string>();
    public decimal Remaining => Invoice.Total - Applications.Sum(a => a.Amount);
    [BindProperty] public InvoiceInput Input { get; set; } = new();
    public override OperationFailure? Failure => BlockedDecision is { } decision && BlockedOperation is { } operation
        ? OrderFinanceFailure.Describe(operation, decision) : null;
    public static IReadOnlyList<OperationForm> OperationForms { get; } =
    [
        new("Post", "Post invoice", "Record the invoice in accounting", "Turn a draft vendor bill into a posted payable: the amount owed to the vendor. Posting moves the matched value from receipt accrual into accounts payable (AP), with the invoice and GL journal committed together. It does not send money. Posted invoices cannot be edited.", "The invoice is now an amount owed to the vendor, not proof of payment. Record and post a vendor payment if needed, then apply it to this invoice."),
        new("Cancel", "Cancel draft invoice", "Discard an unposted bill, keeping history", "Cancel an unposted draft and release its reserved quantities. Posted invoices cannot be cancelled.", "Reserved quantities become available for a replacement draft invoice on the source order. This does not reverse a posted bill or move cash."),
        new("Apply", "Apply payment", "Match a posted vendor payment to this bill", "Allocate an existing posted payment to this posted invoice. The graph checks the vendor, dates and available balances. This creates no new GL entry.", "Review the remaining invoice balance. Apply more posted funds if partly settled; a zero balance means this invoice is settled, not that the source order is complete.")
    ];
    public IReadOnlyList<OperationForm> Forms => Invoice?.Kind == InvoiceKind.ExpenseBill
        ? OperationForms.Select(form => form.Action switch {
            "Post" => form with { Guidance = "Posting debits the coded expense lines and credits accounts payable (AP), atomically with the invoice. It does not send money. Posted bills cannot be edited." },
            "Cancel" => form with { Guidance = "Cancel an unposted expense bill, retaining its history. It creates no GL reversal.", Afterwards = "Enter a replacement bill if needed; no receipt reservation is involved." },
            "Apply" => form with { Afterwards = "Review the remaining bill balance. A zero balance means this bill is settled." },
            _ => form
        }).ToArray() : OperationForms;
    public OperationForm SelectedOperation => Forms.FirstOrDefault(form => form.Action == Input.Action) ?? Forms[0];

    public WorkflowHint NextStep => Invoice.Status switch
    {
        DocumentStatus.Draft => new("Review and post the draft bill",
            "A draft is a proposed bill, not yet a posted vendor payable. Review the lines and dates. Post when correct, or cancel the draft if it was prepared in error.",
            "./Details", Invoice.Id, "Post"),
        DocumentStatus.Cancelled when Invoice.Kind == InvoiceKind.ExpenseBill => new("Enter a replacement bill",
            "This standalone draft was cancelled. It had no posted accounting effect.", "./New"),
        _ when Invoice.Kind == InvoiceKind.ExpenseBill && Remaining == 0 => new("This bill is settled",
            "Its posted payments have been fully applied. No purchase order or receipt is involved.", "./Index"),
        DocumentStatus.Cancelled => new("Return to the source order",
            "This draft was cancelled and its reserved quantities were released. Prepare a replacement invoice from the source order if billing is still needed.",
            "/ProcureToPay/Orders/Details", Invoice.PurchaseOrderId),
        _ when Remaining > 0 => new("Match posted vendor payment to the invoice",
            "This invoice is posted but still has an open balance. If a posted payment already exists, apply it here. Otherwise record and post one first, then return. Posting a bill and settling it are different steps.",
            "./Details", Invoice.Id, "Apply"),
        _ => new("This invoice is settled; check the source order",
            "The invoice balance is zero. That does not prove the order is fully received and billed. Review the source order; closing it is a separate operation.",
            "/ProcureToPay/Orders/Details", Invoice.PurchaseOrderId)
    };

    public sealed class InvoiceInput
    {
        public Guid CommandId { get; set; }
        public Guid? ExpectedVersion { get; set; }
        [Required] public string Action { get; set; } = "Post";
        public DateOnly? Date { get; set; }
        [StringLength(50)] public string? PaymentNumber { get; set; }
        public decimal Amount { get; set; }
        [StringLength(1000)] public string? Reason { get; set; }
    }
    public async Task<IActionResult> OnGetAsync(Guid id, CancellationToken ct, string? operation = null)
    {
        if (!await authorizer.IsAllowed("ReadVendorInvoice", id, ct)) return StatusCode(403);
        if (operation is not null && !OperationForms.Any(form => form.Action == operation)) return BadRequest();
        Input = new() { CommandId = Guid.NewGuid(), Date = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime), Action = operation ?? "Post" };
        if (!await Load(id, ct)) return NotFound();
        Input.ExpectedVersion = Invoice.Version;
        if (operation is null && Invoice.Status == DocumentStatus.Posted) Input.Action = "Apply";
        return Page();
    }
    public async Task<IActionResult> OnPostAsync(Guid id, CancellationToken ct)
    {
        if (!await authorizer.IsAllowed("ReadVendorInvoice", id, ct)) return StatusCode(403);
        if (!await Load(id, ct)) return NotFound();
        if (!ModelState.IsValid) return Page();
        bool saved;
        try { saved = await TryWriteAsync(async () =>
        {
            if (Input.CommandId == Guid.Empty) throw new ArgumentException("Reload the operation form.");
            var workflow = Invoice.Kind == InvoiceKind.ExpenseBill ? await processes.Payables(Input.Action == "Post", ct)
                : await processes.Purchasing(Input.Action == "Post", ct);
            DateOnly Date() => Input.Date is { } date && date != default ? date : throw new ArgumentException("An accounting/application date is required.");
            switch (Input.Action)
            {
                case "Post": await workflow.PostVendorInvoice(Input.CommandId, id, Date(), ct, Input.ExpectedVersion); break;
                case "Cancel": await workflow.CancelDraftVendorInvoice(Input.CommandId, id, Input.Reason ?? "", ct, Input.ExpectedVersion); break;
                case "Apply":
                    var number = Input.PaymentNumber?.Trim();
                    var fund = await db.Payments.AsNoTracking().SingleOrDefaultAsync(r => r.Number == number, ct)
                        ?? throw new ArgumentException("Payment number was not found.");
                    await workflow.ApplyVendorPayment(Input.CommandId, id, fund.Id, Input.Amount, Date(), ct, Input.ExpectedVersion); break;
                default: throw new ArgumentException("Unknown invoice action.");
            }
        }); }
        catch (UnauthorizedAccessException) { return StatusCode(403); }
        if (saved) return RedirectToPage(new { id });
        await Load(id, ct);
        return Page();
    }
    private async Task<bool> Load(Guid id, CancellationToken ct)
    {
        Invoice = (await db.Invoices.AsNoTracking().Include(i => i.Lines).Include(i => i.ExpenseLines).SingleOrDefaultAsync(i => i.Id == id, ct))!;
        if (Invoice is null) return false;
        var accountIds = Invoice.ExpenseLines.Select(l => l.AccountId).Distinct().ToArray();
        ExpenseAccountNames = await gl.Accounts.AsNoTracking().Where(a => accountIds.Contains(a.Id))
            .ToDictionaryAsync(a => a.Id, a => a.Number + " · " + a.Name, ct);
        Applications = await db.Applications.AsNoTracking().Where(a => a.InvoiceId == id).OrderBy(a => a.ApplicationDate).ThenBy(a => a.Id)
            .Select(a => new ApplicationRow(a.PaymentId, a.ApplicationDate, a.Amount)).ToListAsync(ct);
        return true;
    }
}
