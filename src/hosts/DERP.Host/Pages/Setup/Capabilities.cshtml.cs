using DERP.Abstractions.Modules;
using DERP.ModuleManagement;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DERP.Web.Pages.Setup;

public sealed class CapabilitiesModel(ModuleQueries queries) : PageModel
{
    public CapabilityReference Reference { get; private set; } = null!;

    public async Task<IActionResult> OnGet(CancellationToken ct)
    {
        try { Reference = await queries.GetCapabilityReference(new(), ct); }
        catch (UnauthorizedAccessException) { return StatusCode(403); }
        return Page();
    }
}
