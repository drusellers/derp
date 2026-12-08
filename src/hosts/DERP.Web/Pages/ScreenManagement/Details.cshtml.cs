using DERP.Abstractions;
using DERP.UI;
using DERP.Web.UiComposition;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DERP.Web.Pages.ScreenManagement;

[ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
[ScreenTemplate(DERP.Web.TagHelpers.EntityScreenTemplate.Editor)]
public sealed class DetailsModel(WidgetRegistry widgets, RecordScreenCatalog records, ScreenTabRegistry tabs,
    ScreenLayoutStore layouts, IOperationAuthorizer authorizer, IUiFeatureAvailability features, ScreenRegistry registry) : PageModel
{
    [BindProperty(SupportsGet = true)] public string ScreenKey { get; set; } = "";
    [BindProperty(SupportsGet = true)] public int PageNumber { get; set; } = 1;
    [BindProperty(SupportsGet = true)] public Guid? Layout { get; set; }
    public RegisteredScreen Screen { get; private set; } = null!;
    public bool Composable => Screen.CompositionKey is { } key && widgets.HasScreen(key);
    public RecordScreenDefinition? Record => records.Find(Screen.CompositionKey);
    public IReadOnlyList<string> Regions => widgets.Regions(ScreenKey);
    public IReadOnlyList<ScreenTabDefinition> Tabs => tabs.ForScreen(ScreenKey);
    public IReadOnlyList<DefaultWidgetPlacement> Defaults => widgets.ForScreen(ScreenKey);
    public IReadOnlyList<WidgetDefinition> Widgets => Record is { } screen
        ? widgets.Regions(ScreenKey).SelectMany(r => widgets.ForContext(screen.ContextType, r)).Distinct().OrderBy(w => w.DisplayName).ToArray()
        : Defaults.Select(p => widgets.Get(p.WidgetKey)).Distinct().ToArray();
    public bool Enabled(WidgetDefinition widget) => widget.RequiredFeature is null || features.IsEnabled(widget.RequiredFeature);
    public bool Enabled(ScreenTabDefinition tab) => tab.RequiredFeature is null || features.IsEnabled(tab.RequiredFeature);
    public ScreenCatalogState State { get; private set; } = new([], []);
    public IReadOnlyList<LayoutSummary> Layouts { get; private set; } = [];
    public bool More { get; private set; }
    public LayoutSnapshot? SelectedLayout { get; private set; }
    public ScreenCatalogSummary? Summary => State.Screens.SingleOrDefault(s => s.ScreenKey == ScreenKey);
    public ScreenCatalogRole? Role(string roleKey) => State.Roles.SingleOrDefault(r => r.ScreenKey == ScreenKey && r.RoleKey == roleKey);

    public IActionResult OnPost() => StatusCode(405);

    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        if (!await authorizer.IsAllowed("ReadScreenLayouts", Guid.Empty, ct)) return StatusCode(403);
        if (!ModelState.IsValid || PageNumber is < 1 or > 100000) return BadRequest();
        var found = registry.All().SingleOrDefault(s => s.Key == ScreenKey);
        if (found is null) return NotFound();
        Screen = found;
        if (!Composable) return Layout is null ? Page() : NotFound();
        try
        {
            State = await layouts.CatalogState([ScreenKey], ct);
            var page = await layouts.List(ScreenKey, 51, (PageNumber - 1) * 50, ct);
            Layouts = page.Take(50).ToArray(); More = page.Count > 50;
            if (Layout is { } id)
            {
                SelectedLayout = await layouts.Get(id, ct);
                if (SelectedLayout.ScreenKey != ScreenKey) return NotFound();
            }
            return Page();
        }
        catch (UnauthorizedAccessException) { return StatusCode(403); }
        catch (KeyNotFoundException) { return NotFound(); }
    }
}
