using DERP.GL;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace DERP.Web.Pages.Finance.Accounts;

public sealed class DetailsModel(GlDbContext db, GlReports reports, TimeProvider clock) : PageModel
{
    [BindProperty(SupportsGet = true)] public DateOnly? From { get; set; }
    [BindProperty(SupportsGet = true)] public DateOnly? To { get; set; }
    public Account Account { get; private set; } = null!;
    public AccountLedger? Ledger { get; private set; }

    public async Task<IActionResult> OnGetAsync(Guid id, CancellationToken ct)
    {
        Account = (await db.Accounts.AsNoTracking().SingleOrDefaultAsync(a => a.Id == id, ct))!;
        if (Account is null) return NotFound();
        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        From ??= new DateOnly(today.Year, 1, 1);
        To ??= today;
        if (From > To) ModelState.AddModelError(nameof(From), "From must not be after To.");
        if (ModelState.IsValid)
            Ledger = await reports.LedgerAsync(Account.Number, From.Value, To.Value, ct);
        return Page();
    }
}
