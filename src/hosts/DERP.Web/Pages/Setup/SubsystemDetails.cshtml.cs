using DERP.Web.UserInterfaceManagement;
using Microsoft.AspNetCore.Mvc;

namespace DERP.Web.Pages.Setup;

public sealed class SubsystemDetailsModel(WorkspaceNavigationResolver navigation, WidgetRegistry widgets, IUiFeatureAvailability features,
    DERP.ModuleManagement.ModuleQueries moduleQueries)
    : ModuleDocumentationPageModel(navigation, widgets, features, moduleQueries)
{
    public ModuleCatalog.DirectoryGroup Subsystem { get; private set; } = null!;

    public async Task<IActionResult> OnGet(string key)
    {
        var result = await LoadCatalog();
        if (result is not Microsoft.AspNetCore.Mvc.RazorPages.PageResult) return result;
        var subsystem = ModuleCatalog.DirectoryGroups(Modules).SingleOrDefault(group => group.IsSubsystem && group.Key == key);
        if (subsystem is null) return NotFound();
        Subsystem = subsystem;
        return Page();
    }
}
