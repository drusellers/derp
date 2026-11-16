using DERP.OrderToCash;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DERP.Web.Pages.Settings;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class FreightModel(FreightSettingsOperations settings, IWebHostEnvironment environment) : PageModel
{
    public FreightSettingsSnapshot? Current { get; private set; }
    public string Scope => environment.EnvironmentName;
    [TempData] public string? SavedMessage { get; set; }

    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        try
        {
            Current = await settings.Read(Scope, ct);
            return Page();
        }
        catch (UnauthorizedAccessException) { return StatusCode(403); }
    }
}
