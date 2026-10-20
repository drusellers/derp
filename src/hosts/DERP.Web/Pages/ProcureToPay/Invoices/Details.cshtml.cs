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
    public sealed class InvoiceInput
    {
        public Guid CommandId { get; set; }
        [Required] public string Action { get; set; } = "Post";
        public DateOnly? Date { get; set; }
        [StringLength(50)] public string? PaymentNumber { get; set; }
        public decimal Amount { get; set; }
        [StringLength(1000)] public string? Reason { get; set; }
    }
    public async Task<IActionResult> OnGetAsync(Guid id, CancellationToken ct)
    {
        Input = new() { CommandId = Guid.NewGuid(), Date = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime) };
        return await Load(id, ct) ? Page() : NotFound();
    }
    public async Task<IActionResult> OnPostAsync(Guid id, CancellationToken ct)
    {
        if (!await Load(id, ct)) return NotFound();
        if (!ModelState.IsValid) return Page();
        var saved = await TryWriteAsync(async () =>
        {
            if (Input.CommandId == Guid.Empty) throw new ArgumentException("Reload the operation form.");
            var workflow = await processes.Purchasing(Input.Action == "Post", ct);
            var date = Input.Date ?? throw new ArgumentException("An accounting/application date is required.");
            switch (Input.Action)
            {
                case "Post": await workflow.PostVendorInvoice(Input.CommandId, id, date, ct); break;
                case "Cancel": await workflow.CancelDraftVendorInvoice(Input.CommandId, id, Input.Reason ?? "", ct); break;
                case "Apply":
                    var number = Input.PaymentNumber?.Trim();
                    var fund = await db.Payments.AsNoTracking().SingleOrDefaultAsync(r => r.Number == number, ct)
                        ?? throw new ArgumentException("Payment number was not found.");
                    await workflow.ApplyVendorPayment(Input.CommandId, id, fund.Id, Input.Amount, date, ct); break;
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
