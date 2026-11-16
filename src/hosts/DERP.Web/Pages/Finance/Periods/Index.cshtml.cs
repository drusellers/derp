using System.ComponentModel.DataAnnotations;
using DERP.GL;
using Microsoft.AspNetCore.Mvc;

namespace DERP.Web.Pages.Finance.Periods;

public sealed class IndexModel(GlPeriodOperations periods, TimeProvider clock) : WritePageModel
{
    [BindProperty(SupportsGet = true), Range(1, 9999)] public int? Year { get; set; }
    [BindProperty] public Guid CommandId { get; set; } = Guid.NewGuid();
    public IReadOnlyList<AccountingPeriod> Periods { get; private set; } = [];

    public async Task OnGetAsync(CancellationToken ct)
    {
        Year ??= clock.GetUtcNow().Year;
        if (ModelState.IsValid) Periods = await periods.List(Year.Value, ct);
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        if (Year is null) ModelState.AddModelError(nameof(Year), "Enter a year.");
        if (ModelState.IsValid && await TryWriteAsync(async () => await periods.CreateYear(CommandId, Year!.Value, ct)))
            return RedirectToPage(new { Year });
        if (Year is >= 1 and <= 9999) Periods = await periods.List(Year.Value, ct);
        return Page();
    }
}
