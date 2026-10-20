using DERP.Receivables;
using DERP.Web.Processes;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
namespace DERP.Web.Pages.OrderToCash.Receipts;
public sealed class DetailsModel(ReceivablesDbContext db, WebProcesses processes, TimeProvider clock) : WritePageModel
{
    public Receipt Document { get; private set; } = null!;
    public IReadOnlyList<ReceiptApplication> Applications { get; private set; } = [];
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
            var workflow = await processes.Sales(true, ct);
            await workflow.PostReceipt(id, date, ct);
        });
        return saved ? RedirectToPage(new { id }) : Page();
    }
    private async Task<bool> Load(Guid id, CancellationToken ct)
    {
        Document = (await db.Receipts.AsNoTracking().SingleOrDefaultAsync(d => d.Id == id, ct))!;
        if (Document is null) return false;
        Applications = await db.Applications.AsNoTracking().Where(a => a.ReceiptId == id).OrderBy(a => a.ApplicationDate).ToListAsync(ct);
        return true;
    }
}
