using System.ComponentModel.DataAnnotations;
using DERP.Payables;
using DERP.Web.Processes;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
namespace DERP.Web.Pages.ProcureToPay.Invoices;
public sealed record ApplicationRow(Guid PaymentId, DateOnly Date, decimal Amount);
public sealed class DetailsModel(PayablesDbContext db, WebProcesses processes, TimeProvider clock) : WritePageModel
{
    public Invoice Invoice { get; private set; } = null!;
    public IReadOnlyList<ApplicationRow> Applications { get; private set; } = [];
    public decimal Remaining => Invoice.Total - Applications.Sum(a => a.Amount);
    [BindProperty] public InvoiceInput Input { get; set; } = new();
    public static IReadOnlyList<OperationForm> OperationForms { get; } =
    [
        new("Post", "Post invoice", "Record the invoice in accounting", "Turn a draft vendor bill into a posted payable: the amount owed to the vendor. Posting moves the matched value from receipt accrual into accounts payable (AP), with the invoice and GL journal committed together. It does not send money. Posted invoices cannot be edited.", "The invoice is now an amount owed to the vendor, not proof of payment. Record and post a vendor payment if needed, then apply it to this invoice."),
        new("Cancel", "Cancel draft invoice", "Discard an unposted bill, keeping history", "Cancel an unposted draft and release its reserved quantities. Posted invoices cannot be cancelled.", "Reserved quantities become available for a replacement draft invoice on the source order. This does not reverse a posted bill or move cash."),
        new("Apply", "Apply payment", "Match a posted vendor payment to this bill", "Allocate an existing posted payment to this posted invoice. The graph checks the vendor, dates and available balances. This creates no new GL entry.", "Review the remaining invoice balance. Apply more posted funds if partly settled; a zero balance means this invoice is settled, not that the source order is complete.")
    ];
    public OperationForm SelectedOperation => OperationForms.FirstOrDefault(form => form.Action == Input.Action) ?? OperationForms[0];

    public WorkflowHint NextStep => Invoice.Status switch
    {
        DocumentStatus.Draft => new("Review and post the draft bill",
            "A draft is a proposed bill, not yet a posted vendor payable. Review the lines and dates. Post when correct, or cancel the draft if it was prepared in error.",
            "./Details", Invoice.Id, "Post"),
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
        [Required] public string Action { get; set; } = "Post";
        public DateOnly? Date { get; set; }
        [StringLength(50)] public string? PaymentNumber { get; set; }
        public decimal Amount { get; set; }
        [StringLength(1000)] public string? Reason { get; set; }
    }
    public async Task<IActionResult> OnGetAsync(Guid id, CancellationToken ct, string? operation = null)
    {
        if (operation is not null && !OperationForms.Any(form => form.Action == operation)) return BadRequest();
        Input = new() { CommandId = Guid.NewGuid(), Date = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime), Action = operation ?? "Post" };
        if (!await Load(id, ct)) return NotFound();
        if (operation is null && Invoice.Status == DocumentStatus.Posted) Input.Action = "Apply";
        return Page();
    }
    public async Task<IActionResult> OnPostAsync(Guid id, CancellationToken ct)
    {
        if (!await Load(id, ct)) return NotFound();
        if (!ModelState.IsValid) return Page();
        var saved = await TryWriteAsync(async () =>
        {
            if (Input.CommandId == Guid.Empty) throw new ArgumentException("Reload the operation form.");
            var workflow = await processes.Purchasing(Input.Action == "Post", ct);
            DateOnly Date() => Input.Date is { } date && date != default ? date : throw new ArgumentException("An accounting/application date is required.");
            switch (Input.Action)
            {
                case "Post": await workflow.PostVendorInvoice(Input.CommandId, id, Date(), ct); break;
                case "Cancel": await workflow.CancelDraftVendorInvoice(Input.CommandId, id, Input.Reason ?? "", ct); break;
                case "Apply":
                    var number = Input.PaymentNumber?.Trim();
                    var fund = await db.Payments.AsNoTracking().SingleOrDefaultAsync(r => r.Number == number, ct)
                        ?? throw new ArgumentException("Payment number was not found.");
                    await workflow.ApplyVendorPayment(Input.CommandId, id, fund.Id, Input.Amount, Date(), ct); break;
                default: throw new ArgumentException("Unknown invoice action.");
            }
        });
        if (saved) return RedirectToPage(new { id });
        await Load(id, ct);
        return Page();
    }
    private async Task<bool> Load(Guid id, CancellationToken ct)
    {
        Invoice = (await db.Invoices.AsNoTracking().Include(i => i.Lines).SingleOrDefaultAsync(i => i.Id == id, ct))!;
        if (Invoice is null) return false;
        Applications = await db.Applications.AsNoTracking().Where(a => a.InvoiceId == id).OrderBy(a => a.ApplicationDate).ThenBy(a => a.Id)
            .Select(a => new ApplicationRow(a.PaymentId, a.ApplicationDate, a.Amount)).ToListAsync(ct);
        return true;
    }
}
