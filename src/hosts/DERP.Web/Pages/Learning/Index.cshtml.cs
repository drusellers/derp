using DERP.Web.UserInterfaceManagement;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DERP.Web.Pages.Learning;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class IndexModel(WorkspaceNavigationResolver navigation) : PageModel
{
    public IReadOnlyList<NavigationLink> Links { get; private set; } = [];
    public async Task OnGetAsync() => Links = (await navigation.Resolve()).All
        .Where(l => l.Destination.Id is "learning" or "glossary" or "decision-graphs")
        .ToArray();
}
