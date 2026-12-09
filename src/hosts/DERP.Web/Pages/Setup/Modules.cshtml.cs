using DERP.Web.UserInterfaceManagement;
using Microsoft.AspNetCore.Mvc;

namespace DERP.Web.Pages.Setup;

public sealed class ModulesModel(WorkspaceNavigationResolver navigation, WidgetRegistry widgets, IUiFeatureAvailability features,
    DERP.ModuleManagement.ModuleQueries moduleQueries)
    : ModuleDocumentationPageModel(navigation, widgets, features, moduleQueries)
{
    public Task<IActionResult> OnGet() => LoadCatalog();
}
