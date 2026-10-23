using DERP.Llm;
using Microsoft.AspNetCore.Mvc;

namespace DERP.Web.Pages.Llm;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class IndexModel(LlmCatalogOperations catalog, LlmProfileOperations profiles, IWebHostEnvironment environment) : WritePageModel
{
    public LlmCatalogStatus Catalog { get; private set; } = null!;
    public LlmProfileList Profiles { get; private set; } = null!;
    public string Scope => environment.EnvironmentName;
    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        try { Catalog = await catalog.Status(ct); Profiles = await profiles.List(Scope, ct); return Page(); }
        catch (UnauthorizedAccessException) { return StatusCode(403); }
    }
}
