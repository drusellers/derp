using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DERP.Web.Pages.Setup;

public sealed class ModulesGraphModel(DERP.ModuleManagement.ModuleQueries moduleQueries) : PageModel
{
    [BindProperty(SupportsGet = true)]
    public bool IncludeHosts { get; set; }

    public string Mermaid { get; private set; } = "";

    public async Task<IActionResult> OnGet()
    {
        try { await moduleQueries.ListModules(new(Limit: 1), HttpContext.RequestAborted); }
        catch (UnauthorizedAccessException) { return StatusCode(StatusCodes.Status403Forbidden); }
        Mermaid = ModuleCatalog.ToMermaid(ModuleCatalog.Select(IncludeHosts));
        return Page();
    }
}
