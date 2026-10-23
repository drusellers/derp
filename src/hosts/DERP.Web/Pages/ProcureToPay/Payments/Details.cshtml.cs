using DERP.Payables;
using DERP.Web.Processes;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
namespace DERP.Web.Pages.ProcureToPay.Payments;
public sealed class DetailsModel(PayablesDbContext db, WebProcesses processes, TimeProvider clock) : WritePageModel
{
    public Payment Document { get; private set; } = null!;
    public IReadOnlyList<PaymentApplication> Applications { get; private set; } = [];
    [BindProperty] public Guid CommandId { get; set; }
    [BindProperty] public DateOnly Date { get; set; }
    public decimal Unapplied => Document.Amount - Applications.Sum(a => a.Amount);
    public async Task<IActionResult> OnGetAsync(Guid id, CancellationToken ct)
    {
        CommandId = Guid.NewGuid();
        Date = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        return await Load(id, ct) ? Page() : NotFound();
    }
    public async Task<IActionResult> OnPostAsync(Guid id, CancellationToken ct)
    {
        if (!await Load(id, ct)) return NotFound();
        if (!ModelState.IsValid) return Page();
        var saved = await TryWriteAsync(async () =>
        {
            if (CommandId == Guid.Empty || Date == default) throw new ArgumentException("A command ID and accounting date are required.");
            var workflow = await processes.Purchasing(true, ct);
            await workflow.PostVendorPayment(CommandId, id, Date, ct);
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
