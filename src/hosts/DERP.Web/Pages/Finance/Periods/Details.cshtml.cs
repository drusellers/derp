using System.ComponentModel.DataAnnotations;
using DERP.GL;
using Microsoft.AspNetCore.Mvc;

namespace DERP.Web.Pages.Finance.Periods;

public sealed class DetailsModel(GlPeriodOperations periods) : WritePageModel
{
    public PeriodDetail Detail { get; private set; } = null!;
    [BindProperty] public Guid CommandId { get; set; } = Guid.NewGuid();
    [BindProperty] public Guid Version { get; set; }
    [BindProperty, Required, StringLength(500)] public string Reason { get; set; } = "";

    public async Task<IActionResult> OnGetAsync(Guid id, CancellationToken ct)
    {
        if (!await Load(id, ct)) return NotFound();
        Version = Detail.Period.Version;
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(Guid id, string action, CancellationToken ct)
    {
        if (!await Load(id, ct)) return NotFound();
        if (ModelState.IsValid && await TryWriteAsync(async () =>
        {
            if (action == "open") await periods.Open(CommandId, id, Version, Reason, ct);
            else if (action == "restrict") await periods.Restrict(CommandId, id, Version, Reason, ct);
            else if (action == "permanently-close")
            {
                if (Request.Form["confirmPermanent"] != "true") throw new ArgumentException("Confirm irreversible permanent close.");
                await periods.PermanentlyClose(CommandId, id, Version, Reason, ct);
            }
            else if (action == "close") await periods.Close(CommandId, id, Version, Reason, ct);
            else if (action == "reopen") await periods.Reopen(CommandId, id, Version, Reason, ct);
            else throw new ArgumentException("Choose an available period transition.");
        })) return RedirectToPage(new { id });
        await Load(id, ct);
        return Page();
    }

    private async Task<bool> Load(Guid id, CancellationToken ct)
    {
        try { Detail = await periods.Detail(id, ct); return true; }
        catch (KeyNotFoundException) { return false; }
    }
}
