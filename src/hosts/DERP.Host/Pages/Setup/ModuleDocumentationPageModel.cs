using DERP.Web.UserInterfaceManagement;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DERP.Web.Pages.Setup;

public abstract class ModuleDocumentationPageModel(WorkspaceNavigationResolver navigation, WidgetRegistry widgets, IUiFeatureAvailability features,
    DERP.ModuleManagement.ModuleQueries moduleQueries) : PageModel
{
    [BindProperty(SupportsGet = true)]
    public bool IncludeHosts { get; set; }

    public IReadOnlyList<ModuleCatalog.Module> Modules { get; private set; } = [];
    protected DERP.ModuleManagement.ModuleQueries ModuleQueries { get; } = moduleQueries;

    private IReadOnlyList<NavigationLink> screens = [];
    private IReadOnlyDictionary<string, DERP.Abstractions.Modules.ModuleDefinition> definitions =
        new Dictionary<string, DERP.Abstractions.Modules.ModuleDefinition>();
    public DERP.Abstractions.Modules.ModuleDefinition? Definition(string assemblyName) => definitions.GetValueOrDefault(assemblyName);

    public IEnumerable<NavigationLink> Screens(string module) =>
        screens.Where(screen => screen.Destination.Module == module);

    public IEnumerable<WidgetDefinition> Widgets(string module) => widgets.All.Where(widget => widget.Module == module);
    public bool Enabled(WidgetDefinition widget) => widget.RequiredFeature is null || features.IsEnabled(widget.RequiredFeature);

    protected async Task<IActionResult> LoadCatalog()
    {
        try
        {
            var page = await ModuleQueries.ListModules(new(Limit: 100), HttpContext.RequestAborted);
            definitions = page.Modules.ToDictionary(module => module.AssemblyName, StringComparer.Ordinal);
        }
        catch (UnauthorizedAccessException) { return StatusCode(StatusCodes.Status403Forbidden); }
        Modules = ModuleCatalog.Select(IncludeHosts);
        screens = (await navigation.Resolve()).All;
        return Page();
    }
}

public sealed record ModuleDetailsView(ModuleCatalog.Module Module, ModuleDocumentationPageModel Catalog, string? Section = null);
