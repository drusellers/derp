using DERP.Web.UserInterfaceManagement;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DERP.Web.Pages.Ui;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ScreenTemplate(DERP.Web.TagHelpers.EntityScreenTemplate.Editor)]
public sealed class IndexModel(WorkspaceNavigationResolver navigation) : PageModel
{
    public sealed record Tool(string Id, string Title, string Description, string Url);
    private static readonly (string Id, string Title, string Description)[] Definitions =
    [
        ("ui-capabilities", "UI capability explorer", "Discover semantic screens, fields, actions, typed contexts, schemas and portability support across registries."),
        ("screens", "Screens", "Browse all routed screens, inspect their templates and static/configurable presentation, and review supported role layouts."),
        ("widgets", "Widgets", "Explore registered widget capabilities, owning modules, configuration metadata, and code-defined placements. No business data is loaded."),
        ("screen-templates", "Screen templates", "Compare List, Master, Editor, and Transaction anatomy with links to implemented examples. Templates are structural patterns, not saved layouts."),
        ("workspaces", "Workspace navigation", "Maintain shared navigation groups and links, and assign them to Work as roles. Navigation preferences do not grant business permissions.")
    ];
    public IReadOnlyList<Tool> Tools { get; private set; } = [];
    public string? ModulesUrl { get; private set; }

    public async Task OnGetAsync()
    {
        var links = (await navigation.Resolve()).All.ToDictionary(l => l.Destination.Id, StringComparer.Ordinal);
        Tools = Definitions.Where(d => links.ContainsKey(d.Id))
            .Select(d => new Tool(d.Id, d.Title, d.Description, links[d.Id].Url)).ToArray();
        ModulesUrl = links.GetValueOrDefault("modules")?.Url;
    }
}
