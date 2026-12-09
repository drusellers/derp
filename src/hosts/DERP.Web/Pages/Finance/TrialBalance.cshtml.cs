using DERP.GL;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DERP.Web.Pages.Finance;

public sealed class TrialBalanceModel(FinancialReports reports, TimeProvider clock) : PageModel
{
    [BindProperty(SupportsGet = true)] public DateOnly? AsOf { get; set; }
    [BindProperty(SupportsGet = true)] public Guid? DimensionSetId { get; set; }
    public TrialBalance? Report { get; private set; }

    public async Task OnGetAsync(CancellationToken ct)
    {
        AsOf ??= DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        if (ModelState.IsValid) Report = await reports.TrialBalance(new(Guid.Empty, DateOnly.MinValue, AsOf.Value, DimensionSetId), ct);
    }
}
