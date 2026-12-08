using DERP.Web.Navigation;
using DERP.Web.UiComposition;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DERP.Web.Pages.Setup;

public sealed class ModulesModel(WorkspaceNavigationResolver navigation, WidgetRegistry widgets, IUiFeatureAvailability features) : PageModel
{
    [BindProperty(SupportsGet = true)]
    public bool IncludeHosts { get; set; }

    public IReadOnlyList<ModuleCatalog.Module> Modules { get; private set; } = [];

    private IReadOnlyList<NavigationLink> screens = [];

    public IEnumerable<NavigationLink> Screens(string module) =>
        screens.Where(screen => screen.Destination.Module == module);

    public IEnumerable<WidgetDefinition> Widgets(string module) => widgets.All.Where(widget => widget.Module == module);
    public bool Enabled(WidgetDefinition widget) => widget.RequiredFeature is null || features.IsEnabled(widget.RequiredFeature);

    public async Task OnGet()
    {
        Modules = ModuleCatalog.Select(IncludeHosts);
        screens = (await navigation.Resolve()).All;
    }
}
