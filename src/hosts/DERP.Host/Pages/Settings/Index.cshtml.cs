using DERP.Web.UserInterfaceManagement;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DERP.Web.Pages.Settings;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class IndexModel(WorkspaceNavigationResolver navigation) : PageModel
{
    public IReadOnlyList<NavigationLink> Links { get; private set; } = [];
    public async Task OnGetAsync() => Links = (await navigation.Resolve()).All
        .Where(l => l.Destination.Category == "Configuration"
            && l.Destination.Id is not ("settings" or "ui-capabilities" or "screens" or "screen-templates" or "widgets" or "workspaces"))
        .ToArray();
}
