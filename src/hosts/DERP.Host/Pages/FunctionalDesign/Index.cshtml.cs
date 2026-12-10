using DERP.FunctionalDesign;
using Microsoft.AspNetCore.Mvc;

namespace DERP.Web.Pages.FunctionalDesign;

public sealed class IndexModel(FunctionalDesignOperations design) : WritePageModel
{
    public IReadOnlyList<DesignDefinition> Definitions => DesignCatalog.All;
    public IReadOnlyList<DesignSummary> Sessions { get; private set; } = [];
    [BindProperty] public Guid CommandId { get; set; } = Guid.NewGuid();
    [BindProperty] public Guid SessionId { get; set; } = Guid.NewGuid();
    [BindProperty] public string? Name { get; set; }
    [BindProperty(SupportsGet = true)] public string? DefinitionId { get; set; } = "sales-tax-and-posting";
    [BindProperty] public int DefinitionVersion { get; set; } = 1;
    [BindProperty] public string? EnvironmentName { get; set; }
    [BindProperty(SupportsGet = true)] public int Offset { get; set; }
    public async Task OnGetAsync(CancellationToken ct) { ModelState.Clear(); await TryWriteAsync(async () => Sessions = await design.List(50, Offset, ct)); }
    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        if (ModelState.IsValid && await TryWriteAsync(async () => await design.Create(new(CommandId, SessionId, Name ?? "", DefinitionId ?? "", DefinitionVersion, EnvironmentName ?? ""), ct)))
            return RedirectToPage("Details", new { id = SessionId });
        await TryWriteAsync(async () => Sessions = await design.List(50, Offset, ct)); return Page();
    }
}
