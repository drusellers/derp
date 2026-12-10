using DERP.Llm;
using Microsoft.AspNetCore.Mvc;

namespace DERP.Web.Pages.Llm;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ModelsModel(LlmCatalogQuery catalog, LlmApprovalOperations approvals, IWebHostEnvironment environment) : WritePageModel
{
    [BindProperty(SupportsGet = true)] public string? Provider { get; set; }
    [BindProperty(SupportsGet = true)] public string? Search { get; set; }
    [BindProperty(SupportsGet = true)] public int PageNumber { get; set; } = 1;
    public CatalogPage Catalog { get; private set; } = null!;
    public IReadOnlyList<ApprovalView> Approvals { get; private set; } = [];
    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        try { Catalog = await catalog.Read(Provider, Search, PageNumber, ct); Approvals = await approvals.List(environment.EnvironmentName, ct); return Page(); }
        catch (UnauthorizedAccessException) { return StatusCode(403); }
        catch (ArgumentException) { return BadRequest(); }
    }
    public static string Price(decimal? value) => value?.ToString("0.##########", System.Globalization.CultureInfo.InvariantCulture) ?? "Unknown";
}
