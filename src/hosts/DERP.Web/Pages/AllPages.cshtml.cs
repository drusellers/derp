using DERP.Web.UserInterfaceManagement;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DERP.Web.Pages;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AllPagesModel(WorkspaceNavigationResolver navigation) : PageModel
{
    [BindProperty(SupportsGet = true)] public string? Search { get; set; }
    [BindProperty(SupportsGet = true)] public string? Category { get; set; }
    public IReadOnlyList<string> Categories { get; private set; } = [];
    public IReadOnlyList<NavigationLink> Links { get; private set; } = [];
    public async Task<IActionResult> OnGetAsync()
    {
        if (Search?.Length > 200 || Category?.Length > 100) return BadRequest();
        var all = (await navigation.Resolve()).All;
        Categories = all.Select(l => l.Destination.Category).Distinct().Order(StringComparer.Ordinal).ToArray();
        var text = Search?.Trim();
        Links = all.Where(l => (string.IsNullOrEmpty(Category) || l.Destination.Category == Category)
            && (string.IsNullOrEmpty(text) || l.Destination.Label.Contains(text, StringComparison.OrdinalIgnoreCase)
                || l.Destination.Description.Contains(text, StringComparison.OrdinalIgnoreCase)
                || l.Destination.Category.Contains(text, StringComparison.OrdinalIgnoreCase)))
            .OrderBy(l => l.Destination.Category, StringComparer.Ordinal).ThenBy(l => l.Destination.Label, StringComparer.Ordinal).Take(100).ToArray();
        return Page();
    }
}
