using DERP.Abstractions;
using DERP.Web.UserInterfaceManagement;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DERP.Web.Pages.WidgetManagement;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ScreenTemplate(DERP.Web.TagHelpers.EntityScreenTemplate.Editor)]
public sealed class DetailsModel(WidgetRegistry registry, ScreenTabRegistry tabs, ScreenRegistry screens,
    IUiFeatureAvailability features, IOperationAuthorizer authorizer, UiCapabilityQueries capabilities) : PageModel
{
    public sealed record CodePlacement(string ScreenKey, string? RegistryKey, string Source, string Region);
    [BindProperty(SupportsGet = true)] public string WidgetKey { get; set; } = "";
    public WidgetDefinition Widget { get; private set; } = null!;
    public IReadOnlyList<CodePlacement> Placements { get; private set; } = [];
    public UiCapabilitySummary? Capability { get; private set; }
    public bool Enabled => Widget.RequiredFeature is null || features.IsEnabled(Widget.RequiredFeature);
    public bool HasApplicabilityRule => Widget.IsApplicable is not null;
    public IActionResult OnPost() => StatusCode(405);

    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        if (!await authorizer.IsAllowed("ReadScreenLayouts", Guid.Empty, ct)) return StatusCode(403);
        if (!registry.TryGet(WidgetKey, out var widget)) return NotFound();
        Widget = widget;
        Capability = await capabilities.GetAsync("widget", widget.Key, ct);
        var registered = screens.All();
        var placements = new List<CodePlacement>();
        foreach (var key in registry.ScreenKeys)
        {
            var routeKey = registered.FirstOrDefault(s => s.CompositionKey == key)?.Key;
            placements.AddRange(registry.ForScreen(key).Where(p => p.WidgetKey == WidgetKey)
                .Select(p => new CodePlacement(key, routeKey, "Code default", p.RegionKey)));
            placements.AddRange(tabs.ForScreen(key).Where(t => !t.UsesRoleLayout)
                .SelectMany(t => t.Placements.Where(p => p.WidgetKey == WidgetKey)
                    .Select(p => new CodePlacement(key, routeKey, "Fixed tab: " + t.Title, p.RegionKey))));
        }
        Placements = placements.OrderBy(p => p.ScreenKey, StringComparer.Ordinal).ThenBy(p => p.Source, StringComparer.Ordinal)
            .ThenBy(p => p.Region, StringComparer.Ordinal).ToArray();
        return Page();
    }
}
