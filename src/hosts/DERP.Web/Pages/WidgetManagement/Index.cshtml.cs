using DERP.Abstractions;
using DERP.Web.UserInterfaceManagement;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DERP.Web.Pages.WidgetManagement;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ScreenTemplate(DERP.Web.TagHelpers.EntityScreenTemplate.List)]
public sealed class IndexModel(WidgetRegistry registry, IUiFeatureAvailability features, IOperationAuthorizer authorizer) : PageModel
{
    [BindProperty(SupportsGet = true)] public string? Search { get; set; }
    [BindProperty(SupportsGet = true)] public int PageNumber { get; set; } = 1;
    public IReadOnlyList<WidgetDefinition> Widgets { get; private set; } = [];
    public int Total { get; private set; }
    public int Matches { get; private set; }
    public bool More => PageNumber * 50 < Matches;
    public bool Enabled(WidgetDefinition widget) => widget.RequiredFeature is null || features.IsEnabled(widget.RequiredFeature);
    public IActionResult OnPost() => StatusCode(405);

    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        if (!await authorizer.IsAllowed("ReadScreenLayouts", Guid.Empty, ct)) return StatusCode(403);
        if (!ModelState.IsValid || Search?.Length > 200 || PageNumber is < 1 or > 100000) return BadRequest();
        var all = registry.All;
        Total = all.Count;
        var search = Search?.Trim();
        var matches = all.Where(w => string.IsNullOrEmpty(search)
            || new[] { w.Key, w.DisplayName, w.Module, w.Permission, w.RequiredFeature ?? "", w.ProcessKey ?? "" }
                .Concat(w.SupportedRegions).Any(value => value.Contains(search, StringComparison.OrdinalIgnoreCase))).ToArray();
        Matches = matches.Length;
        Widgets = matches.Skip((PageNumber - 1) * 50).Take(50).ToArray();
        return Page();
    }
}
