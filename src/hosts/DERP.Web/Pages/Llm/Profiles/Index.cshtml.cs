using DERP.Llm;
using Microsoft.AspNetCore.Mvc;

namespace DERP.Web.Pages.Llm.Profiles;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class IndexModel(LlmProfileOperations profiles, IWebHostEnvironment environment) : WritePageModel
{
    public LlmProfileList Current { get; private set; } = null!;
    public string Scope => environment.EnvironmentName;
    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        try { Current = await profiles.List(Scope, ct); return Page(); }
        catch (UnauthorizedAccessException) { return StatusCode(403); }
    }
    public async Task<IActionResult> OnPostDefaultAsync(Guid? profileId, Guid? expectedVersion, CancellationToken ct)
    {
        try
        {
            if (ModelState.IsValid && await TryWriteAsync(() => profiles.SetDefault(Scope, profileId, expectedVersion, ct))) return RedirectToPage();
            return await OnGetAsync(ct);
        }
        catch (UnauthorizedAccessException) { return StatusCode(403); }
    }
}
