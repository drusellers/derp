using DERP.Payables;
using DERP.Web.Processes;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
namespace DERP.Web.Pages.ProcureToPay.Payments;
public sealed class DetailsModel(PayablesDbContext db, WebProcesses processes, TimeProvider clock) : WritePageModel
{
    public Payment Document { get; private set; } = null!;
    public IReadOnlyList<PaymentApplication> Applications { get; private set; } = [];
    public DateOnly Today => DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
    public decimal Unapplied => Document.Amount - Applications.Sum(a => a.Amount);
    public async Task<IActionResult> OnGetAsync(Guid id, CancellationToken ct) => await Load(id, ct) ? Page() : NotFound();
    public async Task<IActionResult> OnPostAsync(Guid id, Guid commandId, DateOnly date, CancellationToken ct)
    {
        if (!await Load(id, ct)) return NotFound();
        if (!ModelState.IsValid) return Page();
        var saved = await TryWriteAsync(async () =>
        {
            if (commandId == Guid.Empty || date == default) throw new ArgumentException("A command ID and accounting date are required.");
            var workflow = await processes.Purchasing(true, ct);
            await workflow.PostVendorPayment(commandId, id, date, ct);
        });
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
