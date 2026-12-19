using DERP.Web.UserInterfaceManagement;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DERP.Web.Pages.Setup;

public sealed class SubsystemsModel(WorkspaceNavigationResolver navigation, WidgetRegistry widgets, IUiFeatureAvailability features,
    DERP.ModuleManagement.ModuleQueries moduleQueries)
    : ModuleDocumentationPageModel(navigation, widgets, features, moduleQueries)
{
    public IReadOnlyList<ModuleCatalog.DirectoryGroup> Subsystems { get; private set; } = [];

    public async Task<IActionResult> OnGet()
    {
        var result = await LoadCatalog();
        if (result is PageResult)
            Subsystems = ModuleCatalog.DirectoryGroups(Modules).Where(group => group.IsSubsystem).ToArray();
        return result;
    }
}
