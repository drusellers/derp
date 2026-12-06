using DERP.Web.Navigation;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DERP.Web.Pages.Setup;

public sealed class ModulesModel(WorkspaceNavigationResolver navigation) : PageModel
{
    [BindProperty(SupportsGet = true)]
    public bool IncludeHosts { get; set; }

    public IReadOnlyList<ModuleCatalog.Module> Modules { get; private set; } = [];

    private IReadOnlyList<NavigationLink> screens = [];

    public IEnumerable<NavigationLink> Screens(string module) =>
        screens.Where(screen => screen.Destination.Module == module);

    public async Task OnGet()
    {
        Modules = ModuleCatalog.Select(IncludeHosts);
        screens = (await navigation.Resolve()).All;
    }
}
